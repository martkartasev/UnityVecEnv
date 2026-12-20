from typing import Iterable, Iterator, Optional, Sequence, Tuple

import numpy as np
from gymnasium import spaces

from unity_vecenv.protocol.protobuf import communication_pb2 as wire


def space_from_repeated(
    space_protos: Sequence[wire.Space],
    *,
    prefix: str,
    dtype=np.float32,
    default_low: float = -np.inf,
    default_high: float = np.inf,
) -> spaces.Space:
    if len(space_protos) == 1:
        return space_from_proto(space_protos[0], dtype=dtype, default_low=default_low, default_high=default_high)

    return spaces.Dict({
        key: space_from_proto(space_proto, dtype=dtype, default_low=default_low, default_high=default_high)
        for key, space_proto in _unique_keys(space_protos, prefix)
    })


def space_from_proto(
    space_proto: wire.Space,
    *,
    dtype=np.float32,
    default_low: float = -np.inf,
    default_high: float = np.inf,
) -> spaces.Space:
    box = _box_from_proto(space_proto, dtype, default_low, default_high)
    discrete = _discrete_from_proto(space_proto)

    if box is not None and discrete is not None:
        return spaces.Dict({"continuous": box, "discrete": discrete})
    if box is not None:
        return box
    if discrete is not None:
        return discrete
    return spaces.Box(low=np.array([], dtype=dtype), high=np.array([], dtype=dtype), shape=(0,), dtype=dtype)


def visual_spaces_from_repeated(
    space_protos: Sequence[wire.VisualObservationSpace],
    *,
    prefix: str = "visual",
) -> dict[str, spaces.Box]:
    visual_spaces = {}
    for key, space_proto in _unique_keys(space_protos, prefix):
        visual_space = visual_space_from_proto(space_proto)
        if visual_space is not None:
            visual_spaces[key] = visual_space
    return visual_spaces


def visual_space_from_proto(space_proto: wire.VisualObservationSpace) -> Optional[spaces.Box]:
    shape = tuple(int(size) for size in space_proto.shape)
    if not shape:
        return None

    dtype = np.float32 if space_proto.data_type == wire.VISUAL_OBSERVATION_DATA_TYPE_FLOAT32 else np.uint8
    return spaces.Box(
        low=np.full(shape, space_proto.low, dtype=dtype),
        high=np.full(shape, space_proto.high, dtype=dtype),
        shape=shape,
        dtype=dtype,
    )


def _box_from_proto(space_proto: wire.Space, dtype, default_low: float, default_high: float) -> Optional[spaces.Box]:
    size = int(space_proto.continuous_size)
    if size <= 0:
        return None

    low = np.full((size,), default_low, dtype=dtype)
    high = np.full((size,), default_high, dtype=dtype)
    for continuous_range in space_proto.continuous_ranges:
        index = int(continuous_range.index)
        if 0 <= index < size:
            low[index] = continuous_range.min_value
            high[index] = continuous_range.max_value

    return spaces.Box(low=low, high=high, shape=(size,), dtype=dtype)


def _discrete_from_proto(space_proto: wire.Space) -> Optional[spaces.Space]:
    sizes = [int(size) for size in space_proto.discrete_sizes if size > 0]
    if not sizes:
        return None
    if len(sizes) == 1:
        return spaces.Discrete(sizes[0])
    return spaces.MultiDiscrete(np.array(sizes, dtype=np.int64))


def _unique_keys(protos: Iterable, prefix: str) -> Iterator[Tuple[str, object]]:
    used = set()
    for index, proto in enumerate(protos):
        base = proto.name.strip() or f"{prefix}_{index}"
        key = base
        suffix = 1
        while key in used:
            key = f"{base}_{suffix}"
            suffix += 1
        used.add(key)
        yield key, proto
