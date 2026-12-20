import numbers
import subprocess
from typing import Any, Dict, Mapping, Optional, Sequence, Union

import numpy as np
from gymnasium import spaces
from gymnasium.vector import VectorEnv, AutoresetMode

from unity_vecenv.connection import HttpConnection, UnityConnection
from unity_vecenv.environment.network_utils import is_port_in_use
from unity_vecenv.environment.spaces import batch_space, is_empty_placeholder_space
from unity_vecenv.environment.unity_process import start_unity_process
from unity_vecenv.protocol import (
    ActionBatch,
    CustomInfo,
    EnvironmentDescription,
    EnvironmentParameterValue,
    InitializeRequest,
    ObservationBatch,
    ResetRequest,
    StepRequest,
)

_INT32_MIN = -(2 ** 31)
_INT32_MAX = 2 ** 31 - 1


def _normalize_ui_strings(ui_strings: Optional[Sequence[str]]) -> list[str]:
    if ui_strings is None:
        return []

    if isinstance(ui_strings, (str, bytes)):
        raise TypeError("ui_strings must be a sequence of strings or None, not a single string.")

    try:
        normalized = list(ui_strings)
    except TypeError as exc:
        raise TypeError("ui_strings must be a sequence of strings or None.") from exc

    for index, value in enumerate(normalized):
        if not isinstance(value, str):
            raise TypeError(
                f"ui_strings[{index}] must be a string, got {type(value).__name__}."
            )

    return normalized


def _validate_reset_seed(seed: Any, *, label: str) -> int:
    if isinstance(seed, bool) or not isinstance(seed, numbers.Integral):
        raise TypeError(f"{label} must be an integer, got {type(seed).__name__}.")

    value = int(seed)
    if value < _INT32_MIN or value > _INT32_MAX:
        raise ValueError(
            f"{label} must fit a signed int32 ({_INT32_MIN}..{_INT32_MAX}), got {value}."
        )
    return value


def _normalize_reset_seeds(
    seed: Optional[Union[int, Sequence[int]]],
    num_envs: int,
) -> list[Optional[int]]:
    if seed is None:
        return [None] * num_envs

    if isinstance(seed, numbers.Integral) and not isinstance(seed, bool):
        base_seed = _validate_reset_seed(seed, label="seed")
        seeds = []
        for index in range(num_envs):
            seeds.append(_validate_reset_seed(base_seed + index, label=f"seed + env index {index}"))
        return seeds

    if isinstance(seed, (str, bytes)):
        raise TypeError("seed must be an integer, a sequence of integers, or None.")

    try:
        seed_values = list(seed)
    except TypeError as exc:
        raise TypeError("seed must be an integer, a sequence of integers, or None.") from exc

    if len(seed_values) != num_envs:
        raise ValueError(f"seed sequence length must be {num_envs}, got {len(seed_values)}.")

    return [
        _validate_reset_seed(value, label=f"seed[{index}]")
        for index, value in enumerate(seed_values)
    ]


def _normalize_autoreset_mode(mode: Union[AutoresetMode, str]) -> AutoresetMode:
    if isinstance(mode, AutoresetMode):
        normalized = mode
    elif isinstance(mode, str):
        name = mode.strip().lower().replace("-", "_")
        modes_by_name = {
            "next_step": AutoresetMode.NEXT_STEP,
            "samestep": AutoresetMode.SAME_STEP,
            "same_step": AutoresetMode.SAME_STEP,
            "nextstep": AutoresetMode.NEXT_STEP,
        }
        if name not in modes_by_name:
            raise ValueError(f"Unsupported autoreset mode '{mode}'; expected 'next_step' or 'same_step'.")
        normalized = modes_by_name[name]
    else:
        raise TypeError("autoreset_mode must be a gymnasium AutoresetMode or string.")

    if normalized not in (AutoresetMode.NEXT_STEP, AutoresetMode.SAME_STEP):
        raise ValueError(f"Unsupported autoreset mode {normalized}; only next-step and same-step are implemented.")
    return normalized


def _normalize_environment_parameters(
    parameters: Optional[Mapping[str, EnvironmentParameterValue]],
) -> Dict[str, EnvironmentParameterValue]:
    if parameters is None:
        return {}

    normalized: Dict[str, EnvironmentParameterValue] = {}
    for raw_key, value in parameters.items():
        key = str(raw_key).strip()
        if not key:
            raise ValueError("Environment parameter key cannot be empty.")
        if key in normalized:
            raise ValueError(f"Duplicate environment parameter key '{key}'.")
        normalized[key] = value

    return normalized


def _per_env_rows(values: Any, num_envs: int, name: str) -> np.ndarray:
    array = np.asarray(values)
    if array.ndim == 0 or array.shape[0] != num_envs:
        raise ValueError(f"{name} must have {num_envs} rows, got shape {array.shape}.")
    return array.reshape((num_envs, -1))


def _single_discrete_column(discrete: np.ndarray) -> np.ndarray:
    if discrete.shape[1] != 1:
        raise RuntimeError("Expected one discrete value per environment in batched observation.")
    return discrete[:, 0]


def _required_discrete(discrete: np.ndarray) -> np.ndarray:
    if discrete.shape[1] == 0:
        raise RuntimeError("Expected discrete batched observation payload.")
    return discrete


def _shape_state_observation(space: spaces.Space, batch: ObservationBatch):
    if isinstance(space, spaces.Box):
        return batch.continuous.astype(space.dtype, copy=False)

    if isinstance(space, spaces.Discrete):
        return _single_discrete_column(batch.discrete)

    if isinstance(space, (spaces.MultiDiscrete, spaces.MultiBinary)):
        return _required_discrete(batch.discrete)

    if isinstance(space, spaces.Dict):
        shaped = {}
        if "continuous" in space.spaces:
            shaped["continuous"] = batch.continuous.astype(space.spaces["continuous"].dtype, copy=False)
        if "discrete" in space.spaces:
            if isinstance(space.spaces["discrete"], spaces.Discrete):
                shaped["discrete"] = _single_discrete_column(batch.discrete)
            else:
                shaped["discrete"] = _required_discrete(batch.discrete)
        return shaped

    raise TypeError(f"Unsupported single_observation_space: {type(space)}")


class UnityVectorEnv(VectorEnv):

    def __init__(self,
                 executable_path: Optional[str] = None,
                 start_process: bool = True,
                 no_graphics: bool = True,
                 batch_mode: bool = True,
                 time_scale=10,
                 physics_steps_per_action: int = 10,
                 port: int = 50010,
                 num_envs: int = 1,
                 scene_load: str = "",
                 log_file: str = "",
                 env_parameters: Optional[Mapping[str, EnvironmentParameterValue]] = None,
                 autoreset_mode: Union[AutoresetMode, str] = AutoresetMode.NEXT_STEP,
                 reload_scene: bool = False,
                 connection: Optional[UnityConnection] = None):
        super(UnityVectorEnv, self).__init__()
        if connection is not None and executable_path is not None:
            raise ValueError("Pass either connection or executable_path, not both.")

        self.initialization_parameters = _normalize_environment_parameters(env_parameters)
        self.autoreset_mode = _normalize_autoreset_mode(autoreset_mode)

        self.metadata = {
            "autoreset_mode": self.autoreset_mode,
            "num_envs": num_envs,
            "time_scale": time_scale,
            "physics_steps_per_action": physics_steps_per_action,
            "initialization_parameters": dict(self.initialization_parameters),
        }
        self.time_scale = time_scale
        self.physics_steps_per_action = physics_steps_per_action
        self.port = port
        self.process = None

        if connection is None:
            while (start_process and is_port_in_use(self.port) or
                   (not start_process and not is_port_in_use(self.port))):
                self.port += 1
            if start_process:
                self.process = start_unity_process(executable_path, scene_load=scene_load, port=self.port, nr_agents=num_envs, batch_mode=batch_mode, no_graphics=no_graphics, timescale=self.time_scale, log_file=log_file)
            connection = HttpConnection(self.port)
        self.connection = connection

        self.scene_load = scene_load
        self._apply_environment_description(self._initialize(num_envs, reload_scene=reload_scene))

    def reinitialize(
            self,
            num_envs: Optional[int] = None,
            env_parameters: Optional[Mapping[str, EnvironmentParameterValue]] = None,
            autoreset_mode: Optional[Union[AutoresetMode, str]] = None,
            scene_load: Optional[str] = None,
            reload_scene: bool = True,
    ) -> EnvironmentDescription:
        """Re-initialize the running process in place; by default the scene reloads so no episode state carries over."""
        if num_envs is None:
            num_envs = self.num_envs
        if env_parameters is not None:
            self.initialization_parameters = _normalize_environment_parameters(env_parameters)
        if autoreset_mode is not None:
            self.autoreset_mode = _normalize_autoreset_mode(autoreset_mode)
        if scene_load:
            self.scene_load = str(scene_load)
        self.metadata["autoreset_mode"] = self.autoreset_mode
        self.metadata["initialization_parameters"] = dict(self.initialization_parameters)

        description = self._initialize(num_envs, scene_name=scene_load or "", reload_scene=reload_scene)
        self._apply_environment_description(description)
        return description

    def reset(
            self,
            seed: Optional[Union[int, Sequence[int]]] = None,
            options: Optional[dict] = None,
    ):
        request = ResetRequest(
            seeds=_normalize_reset_seeds(seed, self.num_envs),
            initial_values=self._initial_values_from(options),
        )
        result = self.connection.reset(request)

        info: Dict[str, Any] = {}
        self._add_custom_info(info, result.custom_info)
        return self._observation_from(result.observation), info

    def step(self, action, ui_strings: Optional[Sequence[str]] = None):
        request = StepRequest(
            actions=self._action_batch_from(action),
            physics_steps=self.physics_steps_per_action,
            time_scale=self.time_scale,
            ui_strings=tuple(_normalize_ui_strings(ui_strings)),
        )
        result = self.connection.step(request)

        info: Dict[str, Any] = {}
        self._add_custom_info(info, result.custom_info)
        info["final_observation"] = self._observation_from(result.final_observation)
        info["_final_observation"] = result.has_final_observation.copy()
        return self._observation_from(result.observation), result.rewards, result.terminated, result.truncated, info

    def render(self, mode='human'):
        pass

    def close(self):
        self.connection.close()
        if self.process is not None:
            self.process.terminate()
            try:
                self.process.wait(timeout=5)
            except subprocess.TimeoutExpired:
                self.process.kill()
                self.process.wait()

    def _initialize(self, num_envs: int, *, scene_name: str = "", reload_scene: bool = False) -> EnvironmentDescription:
        return self.connection.initialize(InitializeRequest(
            num_envs=num_envs,
            autoreset_mode=self.autoreset_mode,
            parameters=dict(self.initialization_parameters),
            scene_name=scene_name,
            reload_scene=reload_scene,
        ))

    def _apply_environment_description(self, description: EnvironmentDescription) -> None:
        if description.num_envs == 0:
            raise RuntimeError("Failed to initialize environment connection. Number of envs returns 0.")

        self.environment_parameters = dict(description.parameters)
        self.num_envs = int(description.num_envs)
        self.single_action_space = description.action_space
        self._state_observation_space = description.state_observation_space
        self._visual_observation_spaces = dict(description.visual_observation_spaces)
        self.single_observation_space = self._combine_observation_space(
            self._state_observation_space,
            self._visual_observation_spaces,
        )

        self.action_space = batch_space(self.single_action_space, self.num_envs)
        self.observation_space = batch_space(self.single_observation_space, self.num_envs)
        self.metadata["num_envs"] = self.num_envs
        self.metadata["environment_parameters"] = dict(self.environment_parameters)

    @property
    def _has_state_observation(self) -> bool:
        return self._state_observation_space is not None and not is_empty_placeholder_space(self._state_observation_space)

    def _combine_observation_space(self, state_space, visual_spaces):
        if not visual_spaces:
            return state_space

        combined = {}
        if state_space is not None and not is_empty_placeholder_space(state_space):
            combined["state"] = state_space
        combined.update(visual_spaces)

        if len(combined) == 1:
            return next(iter(combined.values()))

        return spaces.Dict(combined)

    def _observation_from(self, batch: ObservationBatch):
        if not self._visual_observation_spaces:
            return _shape_state_observation(self._state_observation_space, batch)

        observation = {}
        if self._has_state_observation:
            observation["state"] = _shape_state_observation(self._state_observation_space, batch)
        observation.update(batch.visual)

        if isinstance(self.single_observation_space, spaces.Dict):
            return observation
        return next(iter(observation.values()))

    def _initial_values_from(self, options: Optional[dict]) -> Optional[np.ndarray]:
        if options is None:
            return None
        if "init" not in options or options["init"] is None:
            raise ValueError('reset options must contain a non-null "init" value.')

        initial_values = np.asarray(options["init"])
        if initial_values.ndim == 0 or initial_values.shape[0] != self.num_envs:
            raise ValueError(
                f'options["init"] first dimension must be {self.num_envs}, got {initial_values.shape}.'
            )
        return initial_values

    def _action_batch_from(self, action) -> ActionBatch:
        space = self.single_action_space

        if isinstance(space, spaces.Box):
            return ActionBatch(self.num_envs, continuous=_per_env_rows(action, self.num_envs, "action").astype(np.float32))

        if isinstance(space, (spaces.Discrete, spaces.MultiDiscrete, spaces.MultiBinary)):
            return ActionBatch(self.num_envs, discrete=_per_env_rows(action, self.num_envs, "action").astype(np.int64))

        if isinstance(space, spaces.Dict):
            continuous = None
            discrete = None
            if "continuous" in action:
                continuous = _per_env_rows(action["continuous"], self.num_envs, 'action["continuous"]').astype(np.float32)
            if "discrete" in action:
                discrete = _per_env_rows(action["discrete"], self.num_envs, 'action["discrete"]').astype(np.int64)
            return ActionBatch(self.num_envs, continuous=continuous, discrete=discrete)

        raise TypeError(f"Unsupported single_action_space: {type(space)}")

    @staticmethod
    def _add_custom_info(info: Dict[str, Any], custom_info: CustomInfo) -> None:
        for key, values in custom_info.values.items():
            mask_key = f"_{key}"
            if key.startswith("_"):
                raise RuntimeError(f"Custom info key '{key}' cannot start with '_' because that prefix is reserved for masks.")
            if key in info or mask_key in info:
                raise RuntimeError(f"Custom info key '{key}' collides with an existing info field.")

            info[key] = values
            info[mask_key] = custom_info.present[key]
