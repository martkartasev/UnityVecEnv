from typing import Protocol

from unity_vecenv.protocol import (
    EnvironmentDescription,
    InitializeRequest,
    ResetRequest,
    ResetResult,
    StepRequest,
    StepResult,
)


class UnityConnection(Protocol):
    def initialize(self, request: InitializeRequest) -> EnvironmentDescription: ...

    def reset(self, request: ResetRequest) -> ResetResult: ...

    def step(self, request: StepRequest) -> StepResult: ...

    def close(self) -> None: ...
