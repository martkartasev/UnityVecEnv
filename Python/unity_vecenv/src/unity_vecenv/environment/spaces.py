import numpy as np
from gymnasium import spaces


def is_empty_placeholder_space(space: spaces.Space | None) -> bool:
    return isinstance(space, spaces.Box) and space.shape == (0,)


def batch_space(single: spaces.Space, num_envs: int) -> spaces.Space:
    if isinstance(single, spaces.Box):
        low = np.broadcast_to(single.low, (num_envs,) + single.shape)
        high = np.broadcast_to(single.high, (num_envs,) + single.shape)
        return spaces.Box(low=low, high=high, dtype=single.dtype)

    if isinstance(single, spaces.Discrete):
        return spaces.MultiDiscrete(np.full((num_envs,), single.n, dtype=np.int64))

    if isinstance(single, spaces.MultiDiscrete):
        nvec = np.broadcast_to(single.nvec, (num_envs,) + single.nvec.shape)
        return spaces.MultiDiscrete(nvec.astype(np.int64))

    if isinstance(single, spaces.MultiBinary):
        return spaces.MultiBinary((num_envs,) + single.shape)

    if isinstance(single, spaces.Dict):
        return spaces.Dict({k: batch_space(v, num_envs) for k, v in single.spaces.items()})

    if isinstance(single, spaces.Tuple):
        return spaces.Tuple(tuple(batch_space(s, num_envs) for s in single.spaces))

    raise TypeError(f"Unsupported space type for batching: {type(single)}")
