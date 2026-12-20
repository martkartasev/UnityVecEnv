import logging
import time
from typing import Optional

import requests

from unity_vecenv.protocol import (
    EnvironmentDescription,
    InitializeRequest,
    MessageSerializer,
    ProtocolError,
    ResetRequest,
    ResetResult,
    StepRequest,
    StepResult,
)
from unity_vecenv.protocol.protobuf import ProtobufSerializer

logger = logging.getLogger(__name__)

DEFAULT_HOST = "127.0.0.1"
INITIALIZE_ENDPOINT = "initialize"
RESET_ENDPOINT = "reset"
STEP_ENDPOINT = "step"


class HttpConnection:
    def __init__(
        self,
        port: int,
        host: str = DEFAULT_HOST,
        serializer: Optional[MessageSerializer] = None,
        *,
        request_timeout: float = 30.0,
        max_attempts: int = 20,
        retry_delay: float = 0.25,
    ):
        self.port = port
        self.host = host
        self.serializer = serializer if serializer is not None else ProtobufSerializer()
        self.request_timeout = request_timeout
        self.max_attempts = max_attempts
        self.retry_delay = retry_delay
        self._session = requests.Session()
        self._description: Optional[EnvironmentDescription] = None
        logger.info("Connecting to Unity at http://%s:%d/", host, port)

    def initialize(self, request: InitializeRequest) -> EnvironmentDescription:
        payload = self._post(INITIALIZE_ENDPOINT, self.serializer.serialize_initialize_request(request))
        self._description = self.serializer.deserialize_initialize_response(payload)
        return self._description

    def reset(self, request: ResetRequest) -> ResetResult:
        description = self._initialized_description()
        payload = self._post(RESET_ENDPOINT, self.serializer.serialize_reset_request(request))
        return self.serializer.deserialize_reset_response(payload, description)

    def step(self, request: StepRequest) -> StepResult:
        description = self._initialized_description()
        payload = self._post(STEP_ENDPOINT, self.serializer.serialize_step_request(request))
        return self.serializer.deserialize_step_response(payload, description)

    def close(self) -> None:
        self._session.close()

    def _initialized_description(self) -> EnvironmentDescription:
        if self._description is None:
            raise RuntimeError("initialize must succeed before reset or step.")
        return self._description

    def _post(self, endpoint: str, body: bytes) -> bytes:
        url = f"http://{self.host}:{self.port}/{endpoint}/"
        last_error: Optional[Exception] = None

        for attempt in range(1, self.max_attempts + 1):
            try:
                response = self._session.post(
                    url,
                    data=body,
                    headers={"Content-Type": self.serializer.content_type},
                    allow_redirects=False,
                    timeout=self.request_timeout,
                )
            except requests.exceptions.RequestException as exc:
                last_error = exc
            else:
                if response.status_code == 200:
                    return response.content
                if 400 <= response.status_code < 500:
                    raise ProtocolError(
                        f"Unity rejected the {endpoint} request with status {response.status_code}: {response.text}"
                    )
                last_error = requests.HTTPError(
                    f"status {response.status_code}: {response.text[:200]}",
                    response=response,
                )

            logger.warning(
                "Request '%s' failed on attempt %d/%d at port %d: %s",
                endpoint,
                attempt,
                self.max_attempts,
                self.port,
                last_error,
            )
            if attempt < self.max_attempts:
                time.sleep(self.retry_delay)

        raise RuntimeError(
            f"Connection failed after {self.max_attempts} attempts to port {self.port} for method '{endpoint}'"
        ) from last_error
