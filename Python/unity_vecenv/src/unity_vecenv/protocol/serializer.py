from typing import Protocol

from unity_vecenv.protocol.messages import (
    EnvironmentDescription,
    InitializeRequest,
    ResetRequest,
    ResetResult,
    StepRequest,
    StepResult,
)


class MessageSerializer(Protocol):
    content_type: str

    def serialize_initialize_request(self, request: InitializeRequest) -> bytes: ...

    def deserialize_initialize_response(self, payload: bytes) -> EnvironmentDescription: ...

    def serialize_reset_request(self, request: ResetRequest) -> bytes: ...

    def deserialize_reset_response(self, payload: bytes, description: EnvironmentDescription) -> ResetResult: ...

    def serialize_step_request(self, request: StepRequest) -> bytes: ...

    def deserialize_step_response(self, payload: bytes, description: EnvironmentDescription) -> StepResult: ...
