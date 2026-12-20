# Development

Everything here is for working on UnityVecEnv itself. Using it needs only the [README](../README.md).

## Python package

From the repository root, install the checkout in editable mode with the `dev` and `onnx` extras, then run the tests and the linter:

```bash
pip install -e "./Python/unity_vecenv[dev,onnx]"
python -m pytest Python/unity_vecenv/tests
ruff check Python/unity_vecenv
```

## Unity package

In a Unity project, choose **Package Manager > + > Install package from disk** and select `Unity/package.json`, or reference the checkout from the project's `Packages/manifest.json`. The path is relative to the `Packages` folder; this example assumes the checkout sits next to the Unity project:

```json
"com.mka.gymvecenv": "file:../../UnityVecEnv/Unity"
```

## Regenerating the protobuf bindings

The wire format is defined in `Protobuf/communication.proto`. After editing it, regenerate both bindings. The Python half needs `grpcio-tools` in the active Python environment (`pip install grpcio-tools`); the C# half needs `protoc` on the path (see the [protobuf releases](https://github.com/protocolbuffers/protobuf/releases)):

```bash
bash ./Protobuf/generate_protos.sh
```

`--help` lists the options: another `.proto` file, another `protoc`, other output directories, or skipping one of the two languages. The generated files live in `Python/unity_vecenv/src/unity_vecenv/protocol/protobuf` and `Unity/Runtime/Scripts/VecEnv/Protocol/Protobuf/Wire`. Use a `protoc` of the protobuf version that generated the checked-in files (the Python header names it), so the runtime floor in `pyproject.toml` stays correct.

Both sides send `ProtocolVersion.PROTOCOL_VERSION_CURRENT` at initialize and refuse a peer with another version. Bump it in the `.proto` with any change an older peer cannot read, such as a renumbered field or a field whose meaning changed. Adding a field the old peer can ignore needs no bump.

## Protocol layers

Each side keeps three layers apart, so the transport or the wire format can be replaced without touching the environment code:

| Layer | Python | Unity |
|---|---|---|
| Environment | `UnityVectorEnv`: Gymnasium spaces, info dicts, argument checks | `GymVecEnvManager`: agents, physics stepping |
| Connection / transport | `connection.UnityConnection`, implemented by `HttpConnection` | `IExternalCommunication`, implemented by `Transport` subclasses such as `HttpTransport` |
| Serializer | `protocol.MessageSerializer`, implemented by `ProtobufSerializer` | `IMessageSerializer`, implemented by `ProtobufSerializer` |

The environment layers exchange the format-neutral types in `unity_vecenv.protocol` and `Scripts.VecEnv.Message`; only the serializers see generated protobuf types.

### Adding a transport

On the Unity side, derive from `Transport`, deserialize each incoming request with an `IMessageSerializer`, pass it to `SubmitInitialize`, `SubmitReset` or `SubmitStep`, and send the serialized result when the returned task completes. Implement `StopReceiving` to close the channel. Register the transport under a name before the scene loads, and start the build with `-transport <name>`:

```csharp
[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
private static void RegisterTransport()
{
    TransportRegistry.Register("pipe", settings => new PipeTransport(new ProtobufSerializer(), settings.Port));
}
```

On the Python side, implement the four methods of `UnityConnection` (`initialize`, `reset`, `step`, `close`) and pass an instance to the environment. With a connection, `UnityVectorEnv` neither searches for a port nor launches a process:

```python
env = UnityVectorEnv(connection=PipeConnection(...), num_envs=4)
```

`FakeConnection` in `tests/fake_connection.py` is the smallest example, and the tests use it to exercise the environment without Unity.

## Releasing

Set the same version in `Python/unity_vecenv/pyproject.toml` and `Unity/package.json`, commit, and push a tag `vX.Y.Z`. The publish workflow refuses a tag unless it has that form and both files carry exactly `X.Y.Z`; it then builds the Python package, runs the tests against the built wheel and uploads it to PyPI. The Unity package is installed straight from the tag.
