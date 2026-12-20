import numpy as np
import pytest
from gymnasium import spaces
from gymnasium.vector import AutoresetMode

from protobuf_fixtures import batched_observation, f32, flags, i32, initialize_response, step_response
from unity_vecenv.protocol import (
    ActionBatch,
    InitializeRequest,
    ProtocolMismatchError,
    ResetRequest,
    StepRequest,
)
from unity_vecenv.protocol.protobuf import PROTOCOL_VERSION, ProtobufSerializer
from unity_vecenv.protocol.protobuf import communication_pb2 as wire

serializer = ProtobufSerializer()


def _description(**kwargs):
    return serializer.deserialize_initialize_response(initialize_response(**kwargs).SerializeToString())


def test_initialize_request_carries_protocol_version_and_settings():
    payload = serializer.serialize_initialize_request(InitializeRequest(
        num_envs=4,
        autoreset_mode=AutoresetMode.SAME_STEP,
        parameters={"name": "a", "count": 2, "scale": 0.5},
        scene_name="Arena",
        reload_scene=True,
    ))

    message = wire.InitializeRequest.FromString(payload)
    assert message.protocol_version == PROTOCOL_VERSION
    assert message.auto_reset_mode == wire.AUTO_RESET_MODE_SAME_STEP
    assert message.num_envs == 4
    assert message.scene_name == "Arena"
    assert message.reload_scene
    assert [(p.key, p.WhichOneof("value")) for p in message.parameters] == [
        ("name", "string_value"),
        ("count", "int_value"),
        ("scale", "float_value"),
    ]


def test_initialize_request_rejects_unsupported_parameter_type():
    with pytest.raises(TypeError, match="Unsupported environment parameter 'bad'"):
        serializer.serialize_initialize_request(InitializeRequest(
            num_envs=1,
            autoreset_mode=AutoresetMode.NEXT_STEP,
            parameters={"bad": [1, 2]},
        ))


def test_initialize_response_becomes_environment_description():
    description = _description(num_envs=2, observation_size=3, action_size=2, discrete_actions=(4,))

    assert description.num_envs == 2
    assert description.parameters == {"difficulty": 3}
    assert isinstance(description.state_observation_space, spaces.Box)
    assert description.state_observation_space.low.tolist() == [-5.0, -np.inf, -np.inf]
    assert description.state_observation_space.high.tolist() == [5.0, np.inf, np.inf]
    assert isinstance(description.action_space, spaces.Dict)
    assert description.action_space["continuous"].low.tolist() == [-1.0, -1.0]
    assert description.action_space["continuous"].high.tolist() == [1.0, 1.0]
    assert description.action_space["discrete"] == spaces.Discrete(4)
    assert description.visual_observation_spaces == {}


def test_initialize_response_from_other_protocol_version_is_refused():
    payload = initialize_response(protocol_version=wire.PROTOCOL_VERSION_UNSPECIFIED).SerializeToString()

    with pytest.raises(ProtocolMismatchError) as error:
        serializer.deserialize_initialize_response(payload)

    assert error.value.unity_version == wire.PROTOCOL_VERSION_UNSPECIFIED
    assert error.value.supported_version == PROTOCOL_VERSION


def test_reset_request_sends_only_envs_with_seed_or_initial_values():
    seeded = wire.ResetRequest.FromString(serializer.serialize_reset_request(ResetRequest(seeds=[None, 7, None])))
    assert [(p.index, p.seed) for p in seeded.envs_to_reset] == [(1, 7)]
    assert not seeded.envs_to_reset[0].continuous

    initialized = wire.ResetRequest.FromString(serializer.serialize_reset_request(ResetRequest(
        seeds=[None, None],
        initial_values=np.array([[1.0, 2.0], [3.0, 4.0]]),
    )))
    assert [list(p.continuous) for p in initialized.envs_to_reset] == [[1.0, 2.0], [3.0, 4.0]]
    assert not any(p.HasField("seed") for p in initialized.envs_to_reset)


def test_step_request_has_one_action_per_env():
    payload = serializer.serialize_step_request(StepRequest(
        actions=ActionBatch(
            num_envs=2,
            continuous=np.array([[0.5, -0.5], [1.0, 0.0]], dtype=np.float32),
            discrete=np.array([[3], [1]]),
        ),
        physics_steps=5,
        time_scale=2.0,
        ui_strings=("hello",),
    ))

    message = wire.StepRequest.FromString(payload)
    assert message.physics_steps == 5
    assert message.time_scale == 2.0
    assert list(message.ui_strings) == ["hello"]
    assert [list(a.continuous) for a in message.actions] == [[0.5, -0.5], [1.0, 0.0]]
    assert [list(a.discrete) for a in message.actions] == [[3], [1]]


def test_reset_response_decodes_observation_and_sparse_custom_info():
    description = _description(num_envs=3, observation_size=2)
    response = wire.ResetResponse(
        observation=batched_observation([[1, 2], [3, 4], [5, 6]]),
        custom_indices_i32=i32(2),
    )
    response.custom.keys.append("speed")
    response.custom.values_f32 = f32(9.5)
    response.custom.present = flags(True)
    response.custom.keys_vector3.append("position")
    response.custom.values_vector3_f32 = f32(1, 2, 3)
    response.custom.present_vector3 = flags(True)

    result = serializer.deserialize_reset_response(response.SerializeToString(), description)

    assert result.observation.continuous.tolist() == [[1, 2], [3, 4], [5, 6]]
    assert result.observation.discrete.shape == (3, 0)
    assert result.custom_info.values["speed"].tolist() == [0.0, 0.0, 9.5]
    assert result.custom_info.present["speed"].tolist() == [False, False, True]
    assert result.custom_info.values["position"].tolist() == [[0, 0, 0], [0, 0, 0], [1, 2, 3]]


def test_step_response_scatters_final_observations_to_their_envs():
    description = _description(num_envs=3, observation_size=2)
    response = step_response(
        [[1, 1], [2, 2], [3, 3]],
        rewards=(0.5, 1.0, -1.0),
        terminated=(False, True, False),
        truncated=(False, False, True),
        final_indices=(2, 1),
        final_rows=[[30, 30], [20, 20]],
    )

    result = serializer.deserialize_step_response(response.SerializeToString(), description)

    assert result.rewards.tolist() == [0.5, 1.0, -1.0]
    assert result.terminated.tolist() == [False, True, False]
    assert result.truncated.tolist() == [False, False, True]
    assert result.has_final_observation.tolist() == [False, True, True]
    assert result.final_observation.continuous.tolist() == [[0, 0], [20, 20], [30, 30]]


def test_step_response_decodes_visual_observations_by_negotiated_shape():
    description = _description(num_envs=2, observation_size=1, visual_shapes={"camera": (2, 2, 1)})
    pixels = np.arange(8, dtype=np.uint8)
    response = step_response([[0], [0]], rewards=(0, 0), terminated=(False, False), truncated=(False, False))
    response.observation.visual.add(name="camera", data=pixels.tobytes())

    result = serializer.deserialize_step_response(response.SerializeToString(), description)

    assert result.observation.visual["camera"].shape == (2, 2, 2, 1)
    assert result.observation.visual["camera"].dtype == np.uint8
    assert result.observation.visual["camera"].ravel().tolist() == pixels.tolist()


@pytest.mark.parametrize("field, payload, message", [
    ("rewards_f32", f32(1.0), "rewards_f32 has 1 float32 values, expected 2"),
    ("dones", flags(True, False, True), "dones has 3 boolean values, expected 2"),
    ("final_indices_i32", i32(5), r"final_indices_i32 contains indices outside \[0, 2\)"),
    ("custom_indices_i32", i32(0, 0), "custom_indices_i32 contains duplicate indices"),
])
def test_step_response_with_inconsistent_sizes_is_rejected(field, payload, message):
    description = _description(num_envs=2, observation_size=1)
    response = step_response([[0], [0]], rewards=(0, 0), terminated=(False, False), truncated=(False, False))
    setattr(response, field, payload)

    with pytest.raises(RuntimeError, match=message):
        serializer.deserialize_step_response(response.SerializeToString(), description)


def test_unparseable_response_is_reported_by_name():
    with pytest.raises(RuntimeError, match="Failed to deserialize step response"):
        serializer.deserialize_step_response(b"\xff\xff\xff", _description())
