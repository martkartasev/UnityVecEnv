import queue
import threading
from concurrent.futures import FIRST_EXCEPTION, Future, wait
from contextlib import suppress
from dataclasses import dataclass
from typing import Any, Callable, Dict, Iterable, List, Mapping, Optional, Sequence, Union

import numpy as np
from gymnasium import spaces
from gymnasium.vector import VectorEnv, AutoresetMode

from unity_vecenv.environment.spaces import batch_space
from unity_vecenv.environment.unity_vector_env import _normalize_reset_seeds, _normalize_ui_strings
from unity_vecenv.protocol import EnvironmentParameterValue


class _EnvWorker:
    def __init__(self, env: VectorEnv):
        self.env = env
        self._closed = False
        self._calls: queue.SimpleQueue = queue.SimpleQueue()
        threading.Thread(target=self._run_calls, daemon=True).start()

    def submit(self, function: Callable, *args, **kwargs) -> Future:
        if self._closed:
            raise RuntimeError("The environment is closed.")
        result: Future = Future()
        self._calls.put((result, function, args, kwargs))
        return result

    def close(self) -> None:
        self._closed = True
        self._calls.put(None)
        _close_ignoring_errors(self.env)

    def _run_calls(self) -> None:
        while True:
            call = self._calls.get()
            if self._closed:
                return
            result, function, args, kwargs = call
            try:
                result.set_result(function(*args, **kwargs))
            except BaseException as error:
                result.set_exception(error)


def _close_ignoring_errors(env: VectorEnv) -> None:
    with suppress(Exception):
        env.close()


@dataclass(frozen=True)
class _Slice:
    start: int
    end: int

    @property
    def size(self) -> int:
        return self.end - self.start


def _split_by_slices(space: spaces.Space, batched, slices: Sequence[_Slice]):
    if isinstance(space, spaces.Box):
        a = np.asarray(batched)
        return [a[slc.start:slc.end] for slc in slices]

    if isinstance(space, spaces.Discrete):
        a = np.asarray(batched, dtype=np.int64)
        return [a[slc.start:slc.end] for slc in slices]

    if isinstance(space, spaces.MultiDiscrete) or isinstance(space, spaces.MultiBinary):
        a = np.asarray(batched, dtype=np.int64)
        return [a[slc.start:slc.end] for slc in slices]

    if isinstance(space, spaces.Dict):
        return [
            {k: _split_by_slices(space.spaces[k], batched[k], [slc])[0] for k in space.spaces.keys()}
            for slc in slices
        ]

    if isinstance(space, spaces.Tuple):
        parts = []
        for slc in slices:
            parts.append(tuple(
                _split_by_slices(subsp, batched[i], [slc])[0]
                for i, subsp in enumerate(space.spaces)
            ))
        return parts

    raise TypeError(f"Unsupported space type: {type(space)}")


def _concat_rows(parts: Iterable[Any], dtype) -> np.ndarray:
    return np.concatenate([np.asarray(part, dtype=dtype) for part in parts], axis=0)


def _concat_by_space(space: spaces.Space, parts: Sequence[Any]):
    if isinstance(space, spaces.Box):
        return _concat_rows(parts, space.dtype)

    if isinstance(space, (spaces.Discrete, spaces.MultiDiscrete, spaces.MultiBinary)):
        return _concat_rows(parts, np.int64)

    if isinstance(space, spaces.Dict):
        return {k: _concat_by_space(space.spaces[k], [p[k] for p in parts]) for k in space.spaces.keys()}

    if isinstance(space, spaces.Tuple):
        return tuple(_concat_by_space(subsp, [p[i] for p in parts]) for i, subsp in enumerate(space.spaces))

    raise TypeError(f"Unsupported space type: {type(space)}")


def _merge_infos(infos: Sequence[Mapping[str, Any]], slices: Sequence[_Slice]) -> Dict[str, Any]:
    merged = {
        key: _merge_info_values(key, [info.get(key) for info in infos], slices)
        for key in _keys_of_any(infos)
    }
    return {key: values for key, values in merged.items() if values is not None}


def _merge_info_values(name: str, values: Sequence[Any], slices: Sequence[_Slice]):
    reported = [value for value in values if value is not None]
    if not reported:
        return None

    if isinstance(reported[0], np.ndarray):
        return _merge_info_rows(name, values, slices, row_like=reported[0])

    if isinstance(reported[0], dict):
        return {
            key: _merge_info_values(
                f"{name}.{key}", [None if value is None else value.get(key) for value in values], slices
            )
            for key in _keys_of_any(reported)
        }

    if isinstance(reported[0], tuple):
        return tuple(
            _merge_info_values(f"{name}[{i}]", [None if value is None else value[i] for value in values], slices)
            for i in range(len(reported[0]))
        )

    return list(values)


def _merge_info_rows(name: str, values: Sequence[Any], slices: Sequence[_Slice], row_like: np.ndarray) -> np.ndarray:
    merged = np.zeros((slices[-1].end,) + row_like.shape[1:], dtype=row_like.dtype)
    for index, (value, rows) in enumerate(zip(values, slices)):
        if value is None:
            continue
        if len(value) != rows.size:
            raise ValueError(f"info '{name}' from Unity instance {index} has {len(value)} rows, expected {rows.size}.")
        merged[rows.start:rows.end] = value
    return merged


def _keys_of_any(mappings: Iterable[Mapping[str, Any]]) -> List[str]:
    return list(dict.fromkeys(key for mapping in mappings for key in mapping))


def _value_shared_by_all(envs: Sequence[VectorEnv], attribute: str):
    expected = getattr(envs[0], attribute, None)
    for index, env in enumerate(envs[1:], start=1):
        actual = getattr(env, attribute, None)
        if actual != expected:
            raise ValueError(
                f"Unity instance {index} reported a different {attribute} than instance 0: {actual} instead of {expected}."
            )
    return expected


class FlattenedVectorEnvThreaded(VectorEnv):
    def __init__(self, envs: Union[Sequence[VectorEnv], Sequence[Callable[[], VectorEnv]]]):
        super().__init__()
        if len(envs) == 0:
            raise ValueError("Need at least one sub-VectorEnv")

        self._pending_operation: Optional[str] = None
        self._pending_results: List[Future] = []
        self.envs: List[VectorEnv] = []

        given_factories = callable(envs[0])
        try:
            for env in envs:
                self.envs.append(env() if given_factories else env)
            self._rebuild_layout()
        except BaseException:
            if given_factories:
                for env in self.envs:
                    _close_ignoring_errors(env)
            raise

        self.workers = [_EnvWorker(env) for env in self.envs]

    def _rebuild_layout(self) -> None:
        """Recompute slices, spaces and metadata from the sub-envs, at construction and after reinitialize."""
        self._slices: List[_Slice] = []
        cur = 0
        for e in self.envs:
            m = int(e.num_envs)
            self._slices.append(_Slice(cur, cur + m))
            cur += m
        self.num_envs = cur

        self.single_action_space = _value_shared_by_all(self.envs, "single_action_space")
        self.single_observation_space = _value_shared_by_all(self.envs, "single_observation_space")
        self.environment_parameters = dict(_value_shared_by_all(self.envs, "environment_parameters") or {})

        self.action_space = batch_space(self.single_action_space, self.num_envs)
        self.observation_space = batch_space(self.single_observation_space, self.num_envs)

        self.metadata = dict(getattr(self.envs[0], "metadata", {}) or {})
        self.metadata["num_envs"] = self.num_envs
        self.metadata.setdefault("autoreset_mode", AutoresetMode.NEXT_STEP)
        self.metadata["environment_parameters"] = dict(self.environment_parameters)

    def reinitialize(
            self,
            num_envs: Optional[int] = None,
            env_parameters: Optional[Mapping[str, EnvironmentParameterValue]] = None,
            autoreset_mode: Optional[Union[AutoresetMode, str]] = None,
            scene_load: Optional[str] = None,
            reload_scene: bool = True,
            timeout: Optional[float] = None,
    ):
        """Re-initialize every instance concurrently; num_envs is per instance, as at construction."""
        kwargs = {
            "num_envs": num_envs,
            "env_parameters": env_parameters,
            "autoreset_mode": autoreset_mode,
            "scene_load": scene_load,
            "reload_scene": reload_scene,
        }
        self._begin("reinitialize", [worker.submit(worker.env.reinitialize, **kwargs) for worker in self.workers])
        descriptions = self._finish("reinitialize", timeout)
        self._rebuild_layout()
        return descriptions

    def reset(
            self,
            *,
            seed: Optional[Union[int, Sequence[int]]] = None,
            options: Optional[dict] = None,
    ):
        self.reset_async(seed=seed, options=options)
        return self.reset_wait()

    def step(
            self,
            actions: np.ndarray,
            ui_strings: Optional[Sequence[str]] = None,
    ):
        self.step_async(actions, ui_strings=ui_strings)
        return self.step_wait()

    def _split_actions(self, actions):
        return _split_by_slices(self.single_action_space, actions, self._slices)

    def _split_inits_from_options(self, options: Optional[dict]) -> List[Optional[dict]]:
        if options is None:
            return [None for _ in self.envs]
        if "init" not in options or options["init"] is None:
            return [options for _ in self.envs]

        init = np.asarray(options["init"])
        if init.shape[0] != self.num_envs:
            raise ValueError(f'options["init"] first dim must be {self.num_envs}, got {init.shape}')

        out = []
        for slc in self._slices:
            o = dict(options)
            o["init"] = init[slc.start:slc.end]
            out.append(o)
        return out

    def _begin(self, operation: str, results: List[Future]) -> None:
        self._pending_operation = operation
        self._pending_results = results

    def _finish(self, operation: str, timeout: Optional[float]) -> List[Any]:
        if self._pending_operation != operation:
            raise RuntimeError(f"{operation}_wait called without pending {operation}_async")

        results = self._pending_results
        finished, unfinished = wait(results, timeout=timeout, return_when=FIRST_EXCEPTION)
        failed_index = next(
            (i for i, result in enumerate(results) if result in finished and result.exception() is not None), None
        )

        if failed_index is None and unfinished:
            raise TimeoutError(f"Timed out waiting for {len(unfinished)} of {len(results)} Unity instances to {operation}.")

        self._pending_operation = None
        self._pending_results = []

        if failed_index is not None:
            error = results[failed_index].exception()
            raise RuntimeError(f"Unity instance {failed_index} failed to {operation}: {error!r}") from error

        return [result.result() for result in results]

    def reset_async(self, seed=None, options=None):
        if self._pending_operation is not None:
            raise RuntimeError("reset_async called while another async call is pending")

        if seed is None:
            seeds_per_env = [None] * len(self.envs)
        else:
            flattened_seeds = _normalize_reset_seeds(seed, self.num_envs)
            seeds_per_env = [flattened_seeds[slc.start:slc.end] for slc in self._slices]

        options_per_env = self._split_inits_from_options(options)

        self._begin("reset", [
            worker.submit(worker.env.reset, seed=env_seeds, options=env_options)
            for worker, env_seeds, env_options in zip(self.workers, seeds_per_env, options_per_env)
        ])

    def reset_wait(self, timeout: Optional[float] = None):
        observations, infos = zip(*self._finish("reset", timeout))
        return (
            _concat_by_space(self.single_observation_space, observations),
            _merge_infos([info or {} for info in infos], self._slices),
        )

    def step_async(self, actions, ui_strings: Optional[Sequence[str]] = None):
        if self._pending_operation is not None:
            raise RuntimeError("step_async called while another async call is pending")

        normalized_ui_strings = tuple(_normalize_ui_strings(ui_strings))
        overlay = {"ui_strings": normalized_ui_strings} if normalized_ui_strings else {}
        self._begin("step", [
            worker.submit(worker.env.step, env_actions, **overlay)
            for worker, env_actions in zip(self.workers, self._split_actions(actions))
        ])

    def step_wait(self, timeout: Optional[float] = None):
        observations, rewards, terminated, truncated, infos = zip(*self._finish("step", timeout))
        return (
            _concat_by_space(self.single_observation_space, observations),
            _concat_rows(rewards, np.float32),
            _concat_rows(terminated, np.bool_),
            _concat_rows(truncated, np.bool_),
            _merge_infos([info or {} for info in infos], self._slices),
        )

    def close(self):
        for worker in self.workers:
            worker.close()
