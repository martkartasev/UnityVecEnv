import os
from pathlib import Path

import numpy as np
import pytest
from gymnasium.vector import AutoresetMode

from unity_vecenv.protocol import ActionBatch, InitializeRequest, ResetRequest, StepRequest
from unity_vecenv.protocol.protobuf import ProtobufSerializer

GOLDEN_DIR = Path(__file__).resolve().parents[3] / "Protobuf" / "golden"
WRITE_GOLDEN = os.environ.get("UNITY_VECENV_WRITE_GOLDEN") == "1"

serializer = ProtobufSerializer()


def _golden(name: str) -> bytes:
    path = GOLDEN_DIR / name
    if not path.exists():
        pytest.skip(f"{path} is missing; regenerate it with Tools/csharp-tests/run-tests.ps1 -WriteGolden")
    return path.read_bytes()


def _assert_matches_golden(name: str, payload: bytes) -> None:
    if WRITE_GOLDEN:
        (GOLDEN_DIR / name).write_bytes(payload)
        return
    assert payload == _golden(name)


def _description():
    return serializer.deserialize_initialize_response(_golden("initialize_response.bin"))


def _observation_rows(offset: float):
    agents = np.arange(3, dtype=np.float32)
    continuous = np.stack([offset + agents + 0.25, -(offset + agents + 0.5)], axis=1)
    discrete = (np.arange(3) + int(offset)).reshape(3, 1)
    camera = np.array(
        [[offset + agent * 10 + pixel + 1 for pixel in range(4)] for agent in range(3)], dtype=np.uint8
    ).reshape(3, 2, 2, 1)
    depth = np.stack([offset + agents, offset + agents + 0.5], axis=1).astype(np.float32).reshape(3, 1, 2, 1)
    return continuous, discrete, camera, depth


def _assert_observation_rows(observation, rows, offset: float):
    continuous, discrete, camera, depth = _observation_rows(offset)
    np.testing.assert_array_equal(observation.continuous[rows], continuous[rows])
    np.testing.assert_array_equal(observation.discrete[rows], discrete[rows])
    np.testing.assert_array_equal(observation.visual["camera"][rows], camera[rows])
    np.testing.assert_array_equal(observation.visual["depth"][rows], depth[rows])


def test_initialize_request_matches_golden_bytes():
    _assert_matches_golden("initialize_request.bin", serializer.serialize_initialize_request(InitializeRequest(
        num_envs=3,
        autoreset_mode=AutoresetMode.SAME_STEP,
        parameters={"mode": "race", "gravity": 9.81, "laps": 3},
        scene_name="Arena",
        reload_scene=True,
    )))


def test_reset_request_matches_golden_bytes():
    _assert_matches_golden("reset_request.bin", serializer.serialize_reset_request(ResetRequest(seeds=[11, None, 13])))


def test_step_request_matches_golden_bytes():
    _assert_matches_golden("step_request.bin", serializer.serialize_step_request(StepRequest(
        actions=ActionBatch(
            num_envs=3,
            continuous=np.array([[0.0, 0.5], [1.0, 1.5], [2.0, 2.5]], dtype=np.float32),
            discrete=np.array([[0, 1], [1, 0], [2, 1]]),
        ),
        physics_steps=5,
        time_scale=2.0,
        ui_strings=["first", "second"],
    )))


def test_initialize_response_from_unity_is_understood():
    description = _description()

    assert description.num_envs == 3
    assert description.parameters == {"mode": "race", "gravity": pytest.approx(9.81), "laps": 3}
    assert description.visual_observation_spaces["camera"].shape == (2, 2, 1)
    assert description.visual_observation_spaces["camera"].dtype == np.uint8
    assert description.visual_observation_spaces["depth"].shape == (1, 2, 1)
    assert description.visual_observation_spaces["depth"].dtype == np.float32
    assert description.visual_observation_spaces["depth"].high.max() == 10


def test_reset_response_from_unity_is_understood():
    result = serializer.deserialize_reset_response(_golden("reset_response.bin"), _description())

    _assert_observation_rows(result.observation, slice(None), offset=0)
    assert result.custom_info.values["spawn"].tolist() == [0, 7, 0]
    assert result.custom_info.present["spawn"].tolist() == [False, True, False]


def test_step_response_from_unity_is_understood():
    result = serializer.deserialize_step_response(_golden("step_response.bin"), _description())

    _assert_observation_rows(result.observation, slice(None), offset=0)
    assert result.rewards.tolist() == [0.5, -1.0, 2.25]
    assert result.terminated.tolist() == [False, True, False]
    assert result.truncated.tolist() == [False, False, True]
    assert result.has_final_observation.tolist() == [False, True, True]
    _assert_observation_rows(result.final_observation, [1, 2], offset=100)

    info = result.custom_info
    assert info.values["distance"].tolist() == [1.5, 0.0, 4.0]
    assert info.present["distance"].tolist() == [True, False, True]
    assert info.values["lap"].tolist() == [3, 0, 0]
    assert info.values["success"].tolist() == [False, False, True]
    assert info.present["success"].tolist() == [False, False, True]
    assert info.values["position"][2].tolist() == [1.0, 2.0, 3.0]
    assert info.values["rotation"][2].tolist() == [0.0, 0.0, 0.0, 1.0]
    assert info.present["rotation"].tolist() == [False, False, True]
