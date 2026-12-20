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

The package has these assemblies:

| Assembly | Contents |
|---|---|
| `MKA.GymVecEnv.Session` | `VecEnvSession`, the backend and transport interfaces, message types, the HTTP transport and the protobuf serializer. It has no UnityEngine references. |
| `MKA.GymVecEnv` | `GymAgent`, the GameObject backend, `GymVecEnv`, `Bootstrap`, observation sources and inference. |
| `MKA.GymVecEnv.Entities` | The Entities backend. It compiles only when `com.unity.entities` 6.5.0 or newer is installed. |
| `MKA.GymVecEnv.Editor` | Inspectors. |
| `MKA.GymVecEnv.Tests` | Editor tests for the session and the wire format. |

## C# tests

The tests in `Unity/Tests/Editor` need only the Session assembly, so they also run outside Unity. This script compiles them with the newest Unity 6 editor's compiler and runs them on its bundled .NET runtime:

```powershell
powershell -ExecutionPolicy Bypass -File Tools/csharp-tests/run-tests.ps1
```

`-UnityEditor <path>` picks another editor, `-Filter <text>` runs only matching tests, and `-WriteGolden` rewrites the golden response files described below.

To run them in the Unity Test Runner instead, add the package to `testables` in the project's `Packages/manifest.json`:

```json
"testables": ["com.mka.gymvecenv"]
```

### Golden wire files

`Protobuf/golden` holds serialized messages that both sides must agree on: Unity writes the response files and Python writes the request files. Each side's tests compare what they produce with the files they write, and decode the files the other side writes. After an intended change to the wire format, regenerate both halves:

```bash
powershell -ExecutionPolicy Bypass -File Tools/csharp-tests/run-tests.ps1 -WriteGolden
UNITY_VECENV_WRITE_GOLDEN=1 python -m pytest Python/unity_vecenv/tests/test_protobuf_golden.py
```

## Regenerating the protobuf bindings

The wire format is defined in `Protobuf/communication.proto`. After editing it, regenerate both bindings. The Python half needs `grpcio-tools` in the active Python environment (`pip install grpcio-tools`); the C# half needs `protoc` on the path (see the [protobuf releases](https://github.com/protocolbuffers/protobuf/releases)):

```bash
bash ./Protobuf/generate_protos.sh
```

`--help` lists the options: another `.proto` file, another `protoc`, other output directories, or skipping one of the two languages. The generated files live in `Python/unity_vecenv/src/unity_vecenv/protocol/protobuf` and `Unity/Runtime/Scripts/VecEnv/Session/Protocol/Protobuf/Wire`. Use a `protoc` of the protobuf version that generated the checked-in files (the Python header names it), so the runtime floor in `pyproject.toml` stays correct.

Both sides send `ProtocolVersion.PROTOCOL_VERSION_CURRENT` at initialize and refuse a peer with another version. Bump it in the `.proto` with any change an older peer cannot read, such as a renumbered field or a field whose meaning changed. Adding a field the old peer can ignore needs no bump.

## Architecture

```mermaid
flowchart TB
    subgraph python["Python"]
        env["UnityVectorEnv"] --> connection["UnityConnection<br/>HttpConnection"]
        connection --> pySerializer["MessageSerializer<br/>ProtobufSerializer"]
    end
    subgraph unity["Unity"]
        driver["Driver<br/>FixedUpdateDriver or EntitiesFixedStepDriver"]
        session["VecEnvSession"]
        transport["IExternalCommunication<br/>HttpTransport"]
        unitySerializer["IMessageSerializer<br/>ProtobufSerializer"]
        backend["IVecEnvBackend<br/>GameObjectBackend or EntitiesBackend"]
        local["ILocalSteppingBackend<br/>actions without Python"]
        driver -->|"Start, Tick, OnPhysicsStepCompleted"| session
        session -->|"requests and results"| transport
        transport --> unitySerializer
        session -->|"batched calls"| backend
        backend -.->|"optional"| local
    end
    connection <-->|"HTTP: initialize, reset, step"| transport
```

The driver and the backend are the two pieces that change between GameObjects and Entities; the transport and serializer change with the protocol. `VecEnvSession` stays the same in both cases.

## Protocol layers

Each side keeps three layers apart, so the transport or the wire format can be replaced without touching the environment code:

| Layer | Python | Unity |
|---|---|---|
| Environment | `UnityVectorEnv`: Gymnasium spaces, info dicts, argument checks | `VecEnvSession`: request state, stepping, auto-reset; the simulation sits behind `IVecEnvBackend` |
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

## Session and backends

`VecEnvSession` owns everything that does not depend on how the simulation is built: the request state machine, seeds, auto-reset and final observations, the lifecycle events, the timeout and stepping without Python. It sees the simulation only through two roles:

- A **backend** implements `IVecEnvBackend`: it spawns agents, applies an `ActionBatch`, and fills reward, state and observation batches. Every call covers all agents at once, so an ECS backend can implement it with a few queries.
- A **driver** ticks the session. It calls `session.Start()` once, `session.Tick()` at the start of every fixed step, and `session.OnPhysicsStepCompleted()` after physics has run.

```mermaid
sequenceDiagram
    participant Driver
    participant Session as VecEnvSession
    participant Backend as IVecEnvBackend
    participant Physics
    Driver->>Session: Tick()
    Session->>Backend: ApplyStep(actions)
    loop physics steps per gym step
        Physics->>Physics: simulate
        Driver->>Session: OnPhysicsStepCompleted()
    end
    Session->>Backend: CollectRewards, AdvanceEpisodes
    Session->>Backend: CollectObservations, CollectInfo
    Session->>Backend: ResetEpisodes(ended agents)
```

| | GameObjects | Entities |
|---|---|---|
| Backend | `GameObjectBackend` | `EntitiesBackend` |
| Driver | `FixedUpdateDriver`: `FixedUpdate`, then `WaitForFixedUpdate` | `EntitiesFixedStepDriver`: two systems at the start and end of `FixedStepSimulationSystemGroup` |

### Adding a backend

1. Implement `IVecEnvBackend`. Initialization runs in steps, `LoadScene` and then `SpawnAgents`, so each may take several frames: return an `IBackendOperation` that completes later, or `CompletedOperation.Instance` when the work is already done. Implement `ILocalSteppingBackend` as well if agents can act without Python.
2. Reuse one of the two drivers, or write a `SessionDriverFactory` that attaches your own and returns an `IDisposable` that detaches it.
3. Start the session from your scene: `GymVecEnv.Start(new MyBackend(), MyDriver.Attach)`.

`FakeBackend` in `Unity/Tests/Editor/Fakes` is the smallest backend, and the session tests use it to check the session without Unity.

## Releasing

Set the same version in `Python/unity_vecenv/pyproject.toml` and `Unity/package.json`, commit, and push a tag `vX.Y.Z`. The publish workflow refuses a tag unless it has that form and both files carry exactly `X.Y.Z`; it then builds the Python package, runs the tests against the built wheel and uploads it to PyPI. The Unity package is installed straight from the tag.
