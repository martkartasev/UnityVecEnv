import socket

import numpy as np
import pytest
from gymnasium import spaces
from gymnasium.vector import AutoresetMode

from fake_connection import NO_CUSTOM_INFO, FakeConnection, box, environment_description, observation_batch
from unity_vecenv import UnityVectorEnv
from unity_vecenv.environment import unity_vector_env
from unity_vecenv.protocol import CustomInfo, ResetResult, StepResult


def test_given_connection_is_initialized_with_constructor_settings():
    connection = FakeConnection(environment_description(num_envs=2))

    env = UnityVectorEnv(
        connection=connection,
        num_envs=2,
        env_parameters={" difficulty ": 3},
        autoreset_mode="same-step",
        reload_scene=True,
    )

    request = connection.initialize_requests[0]
    assert request.num_envs == 2
    assert request.autoreset_mode == AutoresetMode.SAME_STEP
    assert request.parameters == {"difficulty": 3}
    assert request.reload_scene
    assert env.connection is connection
    assert env.process is None
    assert env.environment_parameters == {"difficulty": 3}
    assert env.observation_space.shape == (2, 3)
    assert env.action_space.shape == (2, 2)


def test_connection_and_executable_path_are_exclusive():
    with pytest.raises(ValueError, match="either connection or executable_path"):
        UnityVectorEnv(executable_path="Game.exe", connection=FakeConnection(environment_description()))


def test_empty_environment_is_refused():
    connection = FakeConnection(environment_description(num_envs=0))

    with pytest.raises(RuntimeError, match="Number of envs returns 0"):
        UnityVectorEnv(connection=connection)

    assert connection.closed


def test_reset_sends_per_env_seeds_and_returns_custom_info_with_masks():
    connection = FakeConnection(environment_description(num_envs=2))
    env = UnityVectorEnv(connection=connection)
    connection.next_reset = ResetResult(
        observation=observation_batch([[1, 2, 3], [4, 5, 6]]),
        custom_info=CustomInfo(
            values={"speed": np.array([0.0, 2.5], dtype=np.float32)},
            present={"speed": np.array([False, True])},
        ),
    )

    observation, info = env.reset(seed=10)

    assert connection.reset_requests[0].seeds == [10, 11]
    assert connection.reset_requests[0].initial_values is None
    assert observation.tolist() == [[1, 2, 3], [4, 5, 6]]
    assert info["speed"].tolist() == [0.0, 2.5]
    assert info["_speed"].tolist() == [False, True]


def test_reset_options_require_one_init_row_per_env():
    env = UnityVectorEnv(connection=FakeConnection(environment_description(num_envs=2)))

    with pytest.raises(ValueError, match='first dimension must be 2'):
        env.reset(options={"init": [[1.0]]})


def test_custom_info_keys_cannot_use_mask_prefix():
    connection = FakeConnection(environment_description(num_envs=1))
    env = UnityVectorEnv(connection=connection)
    connection.next_reset = ResetResult(
        observation=observation_batch([[0, 0, 0]]),
        custom_info=CustomInfo(values={"_hidden": np.zeros(1)}, present={"_hidden": np.zeros(1, dtype=bool)}),
    )

    with pytest.raises(RuntimeError, match="reserved for masks"):
        env.reset()


def test_step_batches_actions_and_returns_gymnasium_tuple():
    connection = FakeConnection(environment_description(num_envs=2))
    env = UnityVectorEnv(connection=connection, time_scale=3, physics_steps_per_action=4)
    connection.next_step = StepResult(
        observation=observation_batch([[1, 1, 1], [2, 2, 2]]),
        rewards=np.array([1.0, -1.0], dtype=np.float32),
        terminated=np.array([False, True]),
        truncated=np.array([False, False]),
        custom_info=NO_CUSTOM_INFO,
        final_observation=observation_batch([[0, 0, 0], [9, 9, 9]]),
        has_final_observation=np.array([False, True]),
    )

    observation, rewards, terminated, truncated, info = env.step(
        np.array([[0.1, 0.2], [0.3, 0.4]]),
        ui_strings=["label"],
    )

    request = connection.step_requests[0]
    assert request.physics_steps == 4
    assert request.time_scale == 3
    assert request.ui_strings == ("label",)
    np.testing.assert_allclose(request.actions.continuous, [[0.1, 0.2], [0.3, 0.4]])
    assert request.actions.discrete is None
    assert observation.tolist() == [[1, 1, 1], [2, 2, 2]]
    assert rewards.tolist() == [1.0, -1.0]
    assert terminated.tolist() == [False, True]
    assert truncated.tolist() == [False, False]
    assert info["final_observation"].tolist() == [[0, 0, 0], [9, 9, 9]]
    assert info["_final_observation"].tolist() == [False, True]


def test_step_with_wrong_number_of_actions_is_refused():
    env = UnityVectorEnv(connection=FakeConnection(environment_description(num_envs=2)))

    with pytest.raises(ValueError, match="action must have 2 rows"):
        env.step(np.zeros((3, 2)))


def test_mixed_action_space_sends_both_parts():
    action_space = spaces.Dict({"continuous": box(1), "discrete": spaces.Discrete(3)})
    connection = FakeConnection(environment_description(num_envs=2, action_space=action_space))
    env = UnityVectorEnv(connection=connection)
    connection.next_step = StepResult(
        observation=observation_batch([[0, 0, 0], [0, 0, 0]]),
        rewards=np.zeros(2, dtype=np.float32),
        terminated=np.zeros(2, dtype=bool),
        truncated=np.zeros(2, dtype=bool),
        custom_info=NO_CUSTOM_INFO,
        final_observation=observation_batch([[0, 0, 0], [0, 0, 0]]),
        has_final_observation=np.zeros(2, dtype=bool),
    )

    env.step({"continuous": np.array([[0.5], [-0.5]]), "discrete": np.array([2, 0])})

    actions = connection.step_requests[0].actions
    assert actions.continuous.tolist() == [[0.5], [-0.5]]
    assert actions.discrete.tolist() == [[2], [0]]


def test_visual_and_state_observations_are_combined_into_a_dict():
    camera = spaces.Box(low=0, high=255, shape=(2, 2, 1), dtype=np.uint8)
    connection = FakeConnection(environment_description(num_envs=1, visual={"camera": camera}))
    env = UnityVectorEnv(connection=connection)
    pixels = np.ones((1, 2, 2, 1), dtype=np.uint8)
    connection.next_reset = ResetResult(
        observation=observation_batch([[1, 2, 3]], visual={"camera": pixels}),
        custom_info=NO_CUSTOM_INFO,
    )

    observation, _ = env.reset()

    assert isinstance(env.single_observation_space, spaces.Dict)
    assert set(env.single_observation_space.spaces) == {"state", "camera"}
    assert observation["state"].tolist() == [[1, 2, 3]]
    assert observation["camera"] is pixels


def test_visual_only_observation_is_returned_unwrapped():
    camera = spaces.Box(low=0, high=255, shape=(2, 2, 1), dtype=np.uint8)
    connection = FakeConnection(environment_description(num_envs=1, state_space=box(0), visual={"camera": camera}))
    env = UnityVectorEnv(connection=connection)
    pixels = np.zeros((1, 2, 2, 1), dtype=np.uint8)
    connection.next_reset = ResetResult(
        observation=observation_batch(np.zeros((1, 0)), visual={"camera": pixels}),
        custom_info=NO_CUSTOM_INFO,
    )

    observation, _ = env.reset()

    assert env.single_observation_space == camera
    assert observation is pixels


def test_reinitialize_adopts_the_new_description():
    connection = FakeConnection(environment_description(num_envs=2))
    env = UnityVectorEnv(connection=connection)
    connection.description = environment_description(num_envs=4, state_space=box(5))

    env.reinitialize(num_envs=4, scene_load="Arena")

    request = connection.initialize_requests[-1]
    assert request.num_envs == 4
    assert request.scene_name == "Arena"
    assert request.reload_scene
    assert env.num_envs == 4
    assert env.observation_space.shape == (4, 5)
    assert env.scene_load == "Arena"


def test_close_closes_the_connection():
    connection = FakeConnection(environment_description())
    env = UnityVectorEnv(connection=connection)

    env.close()

    assert connection.closed


@pytest.fixture
def busy_port():
    with socket.socket(socket.AF_INET, socket.SOCK_STREAM) as listener:
        listener.bind(("127.0.0.1", 0))
        listener.listen()
        yield listener.getsockname()[1]


@pytest.fixture
def connected_ports(monkeypatch):
    ports = []

    def connect(port):
        ports.append(port)
        return FakeConnection(environment_description())

    monkeypatch.setattr(unity_vector_env, "HttpConnection", connect)
    return ports


def test_running_unity_is_contacted_only_on_the_given_port(busy_port, connected_ports):
    env = UnityVectorEnv(start_process=False, port=busy_port - 1)

    assert connected_ports == [busy_port - 1]
    assert env.port == busy_port - 1


def test_started_process_gets_the_first_free_port(busy_port, connected_ports, monkeypatch):
    launches = []
    monkeypatch.setattr(unity_vector_env, "start_unity_process", lambda path, **settings: launches.append(settings["port"]))

    env = UnityVectorEnv("Game.exe", port=busy_port)

    assert env.port > busy_port
    assert launches == connected_ports == [env.port]
