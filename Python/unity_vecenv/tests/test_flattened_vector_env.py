import numpy as np

from fake_connection import NO_CUSTOM_INFO, FakeConnection, environment_description, observation_batch
from unity_vecenv import FlattenedVectorEnvThreaded, UnityVectorEnv
from unity_vecenv.protocol import StepResult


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
