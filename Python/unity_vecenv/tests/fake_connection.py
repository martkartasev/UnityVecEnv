import numpy as np
from gymnasium import spaces

from unity_vecenv.protocol import CustomInfo, EnvironmentDescription, ObservationBatch

NO_CUSTOM_INFO = CustomInfo(values={}, present={})


def observation_batch(rows, visual=None, discrete=None):
    rows = np.asarray(rows, dtype=np.float32)
    if discrete is None:
        discrete = np.zeros((rows.shape[0], 0), dtype=np.int32)
    return ObservationBatch(continuous=rows, discrete=np.asarray(discrete, dtype=np.int32), visual=visual or {})


class FakeConnection:
    def __init__(self, description: EnvironmentDescription):
        self.description = description
        self.initialize_requests = []
        self.reset_requests = []
        self.step_requests = []
        self.next_reset = None
        self.next_step = None
        self.closed = False

    def initialize(self, request):
        self.initialize_requests.append(request)
        return self.description

    def reset(self, request):
        self.reset_requests.append(request)
        return self.next_reset

    def step(self, request):
        self.step_requests.append(request)
        return self.next_step

    def close(self):
        self.closed = True


def box(size, low=-1.0, high=1.0):
    return spaces.Box(low=low, high=high, shape=(size,), dtype=np.float32)


def environment_description(num_envs=2, action_space=None, state_space=None, visual=None):
    return EnvironmentDescription(
        num_envs=num_envs,
        action_space=action_space if action_space is not None else box(2),
        state_observation_space=state_space if state_space is not None else box(3),
        visual_observation_spaces=visual or {},
        parameters={"difficulty": 3},
    )
