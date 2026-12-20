from unity_vecenv.protocol.protobuf.communication_pb2 import InitializeRequest


def test_generated_protobuf_round_trip():
    message = InitializeRequest(num_envs=8)
    decoded = InitializeRequest.FromString(message.SerializeToString())

    assert decoded.num_envs == 8
