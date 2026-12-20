import numpy as np

from unity_vecenv.protocol.protobuf import communication_pb2 as wire


def f32(*values) -> bytes:
    return np.asarray(values, dtype="<f4").tobytes()


def i32(*values) -> bytes:
    return np.asarray(values, dtype="<i4").tobytes()


def flags(*values) -> bytes:
    return np.asarray(values, dtype=np.bool_).tobytes()


def initialize_response(
    *,
    num_envs: int = 2,
    observation_size: int = 3,
    action_size: int = 2,
    discrete_actions=(),
    visual_shapes=None,
    protocol_version: int = wire.PROTOCOL_VERSION_CURRENT,
) -> wire.InitializeResponse:
    response = wire.InitializeResponse(protocol_version=protocol_version, num_envs=num_envs)
    observation = response.single_observation_space.add(name="state" if visual_shapes else "", continuous_size=observation_size)
    observation.continuous_ranges.add(index=0, min_value=-5.0, max_value=5.0)
    action = response.single_action_space.add(continuous_size=action_size)
    action.discrete_sizes.extend(discrete_actions)
    for name, shape in (visual_shapes or {}).items():
        response.single_visual_observation_space.add(
            name=name,
            shape=list(shape),
            data_type=wire.VISUAL_OBSERVATION_DATA_TYPE_UINT8,
            low=0,
            high=255,
        )
    response.parameters.add(key="difficulty", int_value=3)
    return response


def batched_observation(rows, visual=None) -> wire.BatchedObservation:
    rows = np.asarray(rows, dtype=np.float32)
    observation = wire.BatchedObservation(
        num_envs=rows.shape[0],
        continuous_size=rows.shape[1],
        continuous_f32=rows.astype("<f4").tobytes(),
    )
    for name, data in (visual or {}).items():
        observation.visual.add(name=name, data=np.asarray(data, dtype=np.uint8).tobytes())
    return observation


def step_response(
    observation_rows,
    *,
    rewards,
    terminated,
    truncated,
    final_indices=(),
    final_rows=None,
) -> wire.StepResponse:
    response = wire.StepResponse(
        observation=batched_observation(observation_rows),
        rewards_f32=f32(*rewards),
        dones=flags(*terminated),
        truncates=flags(*truncated),
        final_indices_i32=i32(*final_indices),
    )
    if final_rows is not None:
        response.final_info.final_observation.CopyFrom(batched_observation(final_rows))
    return response
