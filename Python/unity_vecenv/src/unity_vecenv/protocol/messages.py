from dataclasses import dataclass, field
from typing import Mapping, Optional, Sequence, Union

import numpy as np
from gymnasium import spaces
from gymnasium.vector import AutoresetMode

EnvironmentParameterValue = Union[str, float, int]


@dataclass(frozen=True)
class InitializeRequest:
    num_envs: int
    autoreset_mode: AutoresetMode
    parameters: Mapping[str, EnvironmentParameterValue] = field(default_factory=dict)
    scene_name: str = ""
    reload_scene: bool = False


@dataclass(frozen=True)
class EnvironmentDescription:
    num_envs: int
    action_space: spaces.Space
    state_observation_space: spaces.Space
    visual_observation_spaces: Mapping[str, spaces.Box]
    parameters: Mapping[str, EnvironmentParameterValue]


@dataclass(frozen=True)
class ResetRequest:
    seeds: Sequence[Optional[int]]
    initial_values: Optional[np.ndarray] = None


@dataclass(frozen=True)
class ActionBatch:
    num_envs: int
    continuous: Optional[np.ndarray] = None
    discrete: Optional[np.ndarray] = None


@dataclass(frozen=True)
class StepRequest:
    actions: ActionBatch
    physics_steps: int
    time_scale: float
    ui_strings: Sequence[str] = ()


@dataclass(frozen=True)
class ObservationBatch:
    continuous: np.ndarray
    discrete: np.ndarray
    visual: Mapping[str, np.ndarray]

    @property
    def num_envs(self) -> int:
        return int(self.continuous.shape[0])


@dataclass(frozen=True)
class CustomInfo:
    values: Mapping[str, np.ndarray]
    present: Mapping[str, np.ndarray]


@dataclass(frozen=True)
class ResetResult:
    observation: ObservationBatch
    custom_info: CustomInfo


@dataclass(frozen=True)
class StepResult:
    observation: ObservationBatch
    rewards: np.ndarray
    terminated: np.ndarray
    truncated: np.ndarray
    custom_info: CustomInfo
    final_observation: ObservationBatch
    has_final_observation: np.ndarray
