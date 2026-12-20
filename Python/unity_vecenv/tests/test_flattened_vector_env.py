import threading

import numpy as np
import pytest
from gymnasium.vector import VectorEnv

from fake_connection import NO_CUSTOM_INFO, FakeConnection, box, environment_description, observation_batch
from unity_vecenv import FlattenedVectorEnvThreaded, UnityVectorEnv
from unity_vecenv.protocol import CustomInfo, ResetResult, StepResult

NO_ACTIONS = np.zeros((2, 2), dtype=np.float32)


def _env_returning(observation_rows, rewards, terminated):
    num_envs = len(observation_rows)
    connection = FakeConnection(environment_description(num_envs=num_envs))
    connection.next_step = StepResult(
        observation=observation_batch(observation_rows),
        rewards=np.asarray(rewards, dtype=np.float32),
        terminated=np.asarray(terminated),
        truncated=np.zeros(num_envs, dtype=bool),
        custom_info=NO_CUSTOM_INFO,
        final_observation=observation_batch(np.zeros_like(observation_rows, dtype=np.float32)),
        has_final_observation=np.asarray(terminated),
    )
    return UnityVectorEnv(connection=connection, num_envs=num_envs), connection


def test_flattened_env_splits_actions_and_concatenates_results():
    first, first_connection = _env_returning([[1, 1, 1]], rewards=[1.0], terminated=[False])
    second, second_connection = _env_returning([[2, 2, 2], [3, 3, 3]], rewards=[2.0, 3.0], terminated=[False, True])
    env = FlattenedVectorEnvThreaded([first, second])

    actions = np.array([[0.1, 0.1], [0.2, 0.2], [0.3, 0.3]], dtype=np.float32)
    observation, rewards, terminated, _, info = env.step(actions)
    env.close()

    np.testing.assert_allclose(first_connection.step_requests[0].actions.continuous, actions[:1])
    np.testing.assert_allclose(second_connection.step_requests[0].actions.continuous, actions[1:])
    assert env.num_envs == 3
    assert observation.tolist() == [[1, 1, 1], [2, 2, 2], [3, 3, 3]]
    assert rewards.tolist() == [1.0, 2.0, 3.0]
    assert terminated.tolist() == [False, False, True]
    assert info["_final_observation"].tolist() == [False, False, True]
    assert first_connection.closed and second_connection.closed


def _two_instances():
    first, first_connection = _env_returning([[1, 1, 1]], rewards=[1.0], terminated=[False])
    second, second_connection = _env_returning([[2, 2, 2]], rewards=[2.0], terminated=[False])
    return FlattenedVectorEnvThreaded([first, second]), first_connection, second_connection


def _raise_connection_error(request):
    raise ConnectionError("Unity closed")


def test_failed_step_is_raised_and_names_the_instance():
    env, _, second_connection = _two_instances()
    second_connection.step = _raise_connection_error

    env.step_async(NO_ACTIONS)
    with pytest.raises(RuntimeError, match="Unity instance 1 failed to step.*Unity closed") as failure:
        env.step_wait(timeout=5)

    assert isinstance(failure.value.__cause__, ConnectionError)


def test_failed_reset_is_raised_and_names_the_instance():
    env, first_connection, _ = _two_instances()
    first_connection.reset = _raise_connection_error

    env.reset_async()
    with pytest.raises(RuntimeError, match="Unity instance 0 failed to reset.*Unity closed"):
        env.reset_wait(timeout=5)


def test_failed_reinitialize_is_raised_and_names_the_instance():
    env, _, second_connection = _two_instances()
    second_connection.initialize = _raise_connection_error

    with pytest.raises(RuntimeError, match="Unity instance 1 failed to reinitialize.*Unity closed"):
        env.reinitialize(timeout=5)


def test_env_is_usable_after_a_failed_step():
    env, first_connection, second_connection = _two_instances()
    working_step = second_connection.step
    second_connection.step = _raise_connection_error
    env.step_async(NO_ACTIONS)
    with pytest.raises(RuntimeError):
        env.step_wait(timeout=5)

    second_connection.step = working_step
    env.step_async(NO_ACTIONS)
    observation, *_ = env.step_wait(timeout=5)

    assert observation.tolist() == [[1, 1, 1], [2, 2, 2]]


def test_wait_can_be_repeated_after_a_timeout():
    env, _, second_connection = _two_instances()
    unity_answers = threading.Event()
    working_step = second_connection.step

    def slow_step(request):
        unity_answers.wait(timeout=5)
        return working_step(request)

    second_connection.step = slow_step
    env.step_async(NO_ACTIONS)
    with pytest.raises(TimeoutError):
        env.step_wait(timeout=0.05)

    unity_answers.set()
    observation, *_ = env.step_wait(timeout=5)

    assert observation.tolist() == [[1, 1, 1], [2, 2, 2]]


def test_next_step_leaves_earlier_results_untouched():
    env, first_connection, _ = _two_instances()
    observation, rewards, terminated, truncated, _ = env.step(NO_ACTIONS)
    first_connection.next_step = StepResult(
        observation=observation_batch([[9, 9, 9]]),
        rewards=np.array([9.0], dtype=np.float32),
        terminated=np.array([True]),
        truncated=np.array([True]),
        custom_info=NO_CUSTOM_INFO,
        final_observation=observation_batch([[0, 0, 0]]),
        has_final_observation=np.array([True]),
    )

    env.step(NO_ACTIONS)

    assert observation.tolist() == [[1, 1, 1], [2, 2, 2]]
    assert rewards.tolist() == [1.0, 2.0]
    assert terminated.tolist() == [False, False]
    assert truncated.tolist() == [False, False]


@pytest.mark.parametrize("different", [
    {"state_space": box(4)},
    {"state_space": box(3, high=5.0)},
    {"action_space": box(1)},
])
def test_instances_with_different_spaces_are_refused_and_closed(different):
    connections = [
        FakeConnection(environment_description(num_envs=1)),
        FakeConnection(environment_description(num_envs=1, **different)),
    ]
    factories = [lambda connection=connection: UnityVectorEnv(connection=connection) for connection in connections]

    with pytest.raises(ValueError, match="Unity instance 1 reported a different single_"):
        FlattenedVectorEnvThreaded(factories)

    assert all(connection.closed for connection in connections)


def test_started_instances_are_closed_when_a_later_one_fails_to_start():
    started = FakeConnection(environment_description(num_envs=1))

    def fail_to_start():
        raise RuntimeError("no executable")

    with pytest.raises(RuntimeError, match="no executable"):
        FlattenedVectorEnvThreaded([lambda: UnityVectorEnv(connection=started), fail_to_start])

    assert started.closed


def test_custom_info_missing_from_one_instance_is_masked_out():
    env, first_connection, second_connection = _two_instances()
    for connection in (first_connection, second_connection):
        connection.next_reset = ResetResult(observation=observation_batch([[0, 0, 0]]), custom_info=NO_CUSTOM_INFO)
    second_connection.next_reset = ResetResult(
        observation=observation_batch([[0, 0, 0]]),
        custom_info=CustomInfo(values={"speed": np.array([2.5])}, present={"speed": np.array([True])}),
    )

    _, info = env.reset()

    assert info["speed"].tolist() == [0.0, 2.5]
    assert info["_speed"].tolist() == [False, True]


class _InfoEnv(VectorEnv):
    num_envs = 1
    single_observation_space = box(1)
    single_action_space = box(2)

    def __init__(self, info):
        self.info = info

    def step(self, actions):
        return np.zeros((1, 1), dtype=np.float32), np.zeros(1), np.zeros(1, dtype=bool), np.zeros(1, dtype=bool), self.info


def test_nested_info_keeps_its_rows_when_an_instance_has_none():
    env = FlattenedVectorEnvThreaded([_InfoEnv({}), _InfoEnv({"episode": {"r": np.array([7.0])}})])

    *_, info = env.step(NO_ACTIONS)

    assert info["episode"]["r"].tolist() == [0.0, 7.0]


def test_info_with_the_wrong_number_of_rows_is_refused():
    env = FlattenedVectorEnvThreaded([_InfoEnv({"speed": np.zeros(1)}), _InfoEnv({"speed": np.zeros(3)})])

    with pytest.raises(ValueError, match="info 'speed' from Unity instance 1 has 3 rows, expected 1"):
        env.step(NO_ACTIONS)
