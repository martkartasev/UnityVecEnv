import threading
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer

import numpy as np
import pytest
from gymnasium.vector import AutoresetMode

from protobuf_fixtures import batched_observation, initialize_response, step_response
from unity_vecenv import UnityVectorEnv
from unity_vecenv.connection import HttpConnection
from unity_vecenv.protocol import InitializeRequest, ProtocolError, ResetRequest
from unity_vecenv.protocol.protobuf import communication_pb2 as wire


class FakeUnityServer:
    def __init__(self, responses):
        self.responses = responses
        self.requests = []
        server = self

        class Handler(BaseHTTPRequestHandler):
            def do_POST(self):
                endpoint = self.path.strip("/")
                body = self.rfile.read(int(self.headers["Content-Length"]))
                server.requests.append((endpoint, self.headers["Content-Type"], body))
                status, payload = server.responses[endpoint]
                self.send_response(status)
                self.send_header("Content-Length", str(len(payload)))
                self.end_headers()
                self.wfile.write(payload)

            def log_message(self, format, *args):
                pass

        self._http = ThreadingHTTPServer(("127.0.0.1", 0), Handler)
        self.port = self._http.server_address[1]
        self._thread = threading.Thread(target=self._http.serve_forever, daemon=True)

    def __enter__(self):
        self._thread.start()
        return self

    def __exit__(self, *exc):
        self._http.shutdown()
        self._http.server_close()


def _ok(message):
    return 200, message.SerializeToString()


def test_env_runs_over_http_against_a_protobuf_peer():
    responses = {
        "initialize": _ok(initialize_response(num_envs=2, observation_size=1)),
        "reset": _ok(wire.ResetResponse(observation=batched_observation([[1], [2]]))),
        "step": _ok(step_response([[3], [4]], rewards=(1, 2), terminated=(False, True), truncated=(False, False))),
    }
    with FakeUnityServer(responses) as unity:
        env = UnityVectorEnv(connection=HttpConnection(unity.port), num_envs=2)
        reset_observation, _ = env.reset(seed=1)
        step_observation, rewards, terminated, _, _ = env.step(np.zeros((2, 2)))
        env.close()

    assert [endpoint for endpoint, _, _ in unity.requests] == ["initialize", "reset", "step"]
    assert {content_type for _, content_type, _ in unity.requests} == {"application/x-protobuf"}
    assert reset_observation.tolist() == [[1], [2]]
    assert step_observation.tolist() == [[3], [4]]
    assert rewards.tolist() == [1, 2]
    assert terminated.tolist() == [False, True]


def test_rejected_request_is_raised_without_retrying():
    responses = {"initialize": (400, b"Client speaks protocol version 9")}
    with FakeUnityServer(responses) as unity:
        connection = HttpConnection(unity.port, retry_delay=0)
        with pytest.raises(ProtocolError, match="status 400: Client speaks protocol version 9"):
            connection.initialize(InitializeRequest(num_envs=1, autoreset_mode=AutoresetMode.NEXT_STEP))

    assert len(unity.requests) == 1


def test_server_errors_are_retried_until_attempts_run_out():
    responses = {"initialize": (500, b"No initialize result produced before timeout")}
    with FakeUnityServer(responses) as unity:
        connection = HttpConnection(unity.port, max_attempts=3, retry_delay=0)
        with pytest.raises(RuntimeError, match="Connection failed after 3 attempts"):
            connection.initialize(InitializeRequest(num_envs=1, autoreset_mode=AutoresetMode.NEXT_STEP))

    assert len(unity.requests) == 3


def test_reset_before_initialize_is_refused():
    connection = HttpConnection(port=1)

    with pytest.raises(RuntimeError, match="initialize must succeed"):
        connection.reset(ResetRequest(seeds=[None]))
