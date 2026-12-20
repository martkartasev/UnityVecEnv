# Unity Usage Guide

## Package Installation

Install the tagged package through **Window -> Package Manager -> + -> Install
package from git URL**, or add it directly to your project's
`Packages/manifest.json`:

```json
{
  "dependencies": {
    "com.mka.gymvecenv": "https://github.com/martkartasev/UnityVecEnv.git?path=/Unity#v0.2.0"
  }
}
```

For local UnityVecEnv development, use **Install package from disk** and select
`./Unity/package.json`.

---

## Scene Setup

### Required components

Your scene needs **at least one agent**: a GameObject with your `GymAgent` subclass attached.

By default, the GameObject backend clones that agent to reach the requested `agentCount`, based on what was configured on the Python end. Alternatively, you can have any number of `GymAgent`s preconfigured in the scene and opt not to send the agent count from the Python side. In that case, the Python environment will be informed of the corresponding count during initialization.

When a scene containing a `GymAgent` or a `GymEnvironmentTemplate` loads, the package starts a GymVecEnv session with the GameObject backend. You do not add anything else to the scene.

### Environment prefab duplication

If you want to duplicate a full environment prefab instead of cloning a single `GymAgent`, add `GymEnvironmentTemplate` to the environment object you want the bootstrapper to pick up.

When a `GymEnvironmentTemplate` is present in the scene:

- The backend duplicates the tagged environment object instead of spawning agent copies.
- The requested count from the API is used when one is provided.
- If no explicit count is provided during initialization, `defaultEnvCount` on the template is used.
- After duplication, the normal initialization path discovers and registers the `GymAgent`s already present inside those duplicated environments.

`GymEnvironmentTemplate` fields:

| Field | Description |
|---|---|
| `cloneRoot` | Optional parent/root object to duplicate. Leave it empty when the component is already on the object that should be cloned. |
| `descriptionAgent` | Optional agent used to define the observation/action spaces. If omitted, the first `GymAgent` found under the cloned environment is used. |
| `cloneOffset` | Local-space offset applied between duplicated environment instances. Useful for laying out copies side by side. |
| `defaultEnvCount` | Number of environment copies to keep when no explicit count is requested during initialization. |

This setup is useful when one logical Gym environment includes more than just the agent itself, for example terrain, props, reset helpers, or a controller that spawns the agent.

## Implementing GymAgent

Subclass `GymAgent` and implement the five abstract methods:

```csharp
using Scripts.VecEnv.Core;
using Scripts.VecEnv.Message;

public class MyAgent : GymAgent
{
    // Called once after all agents are initialized.
    protected override void Initialize() { }

    // Called at the start of each episode.
    protected override void GymReset() { }

    // Apply the action received from Python.
    protected override void SetAction(AgentAction action)
    {
        float move = action.Continuous[0];
        // ...
    }

    // Write the current state into this agent's observation row.
    protected override void CollectObservation(ref AgentObservation observation)
    {
        observation.AppendContinuous(transform.position);
        observation.AppendContinuous(GetComponent<Rigidbody>().linearVelocity);
    }

    // Return the reward for this step.
    protected override float CollectReward() => ComputeMyReward();

    // Return Running, Done, or Truncated.
    protected override EnvironmentState GymStep()
    {
        if (FellOff()) return EnvironmentState.Done;
        return EnvironmentState.Running;
    }
}
```

There are also optional methods you can implement if desired:

```csharp
protected virtual AgentAction ProduceDummyAction(AgentAction dummyAgentAction)
{
    return dummyAgentAction;
}

protected virtual void CollectInfo(CustomInfoBuilder info)
{
}
```

### Inspector configuration

Configure these fields in the Inspector on your agent prefab:

| Field | Description |
|---|---|
| `continuousObservations` | Number of continuous (float) observation values. |
| `discreteObservations` | List of discrete observation sizes (one entry per discrete value). |
| `continuousActions` | Number of continuous (float) action values. |
| `discreteActions` | List of discrete action branch sizes. |
| `gymSteps` | Maximum steps per episode. Agent is auto-truncated when reached. Set to 0 to disable. |
| `inferencePolicy` | Optional ONNX `ModelAsset` for local inference (no Python required). |

### EnvironmentState return values

| Value | Meaning |
|---|---|
| `EnvironmentState.Running` | Episode continues. |
| `EnvironmentState.Done` | Episode ended (terminal). |
| `EnvironmentState.Truncated` | Episode ended due to step limit (non-terminal). |

Returning `Done` or `Truncated` from `GymStep` makes the session reset the agent automatically. With Gymnasium's `SAME_STEP` autoreset mode the reset happens before the step result is sent, and the result carries the final observation; with `NEXT_STEP` it happens right after the result is sent.

### Collecting observations

`AgentObservation` writes straight into the agent's row of the observation batch, so collecting observations allocates nothing:

```csharp
protected override void CollectObservation(ref AgentObservation observation)
{
    observation.AppendContinuous(transform.position);    // Vector3 -> 3 floats
    observation.AppendContinuous(transform.rotation);    // Quaternion -> 4 floats
    observation.AppendContinuous(someFloat);             // single float
    observation.AppendContinuous(someFloatArray);        // float[] or ReadOnlySpan<float>
    observation.AppendDiscrete(someInt);                 // single int
}
```

The total number of appended values must match `continuousObservations` and `discreteObservations` configured in the Inspector. Appending more throws an `InvalidOperationException`; appending fewer logs a warning once and leaves the rest of the row at zero.

### Agent index

`GetGymAgentIndex()` returns the agent's row in every batch, counting from 0 in hierarchy order. Calling it from `Awake` or `OnEnable`, before the agents are registered, registers this agent right away and starts the session if none is running.

### Custom info

Override `CollectInfo` to send per-agent metadata to Python alongside each step result. This is useful for logging episode statistics such as distance travelled or collisions, and it now supports typed values instead of float-only scalars.

```csharp
using Scripts.VecEnv.Message;
using UnityEngine;

protected override void CollectInfo(CustomInfoBuilder info)
{
    info.Add("distance", _totalDistance);          // float -> (num_envs,)
    info.Add("collisions", _collisionCount);       // int -> (num_envs,)
    info.Add("grounded", _isGrounded);             // bool -> (num_envs,)
    info.Add("velocity", _rigidbody.velocity);     // Vector3 -> (num_envs, 3)
    info.Add("rotation", transform.rotation);      // Quaternion -> (num_envs, 4)
}
```

Each key must keep a single type across all agents and steps. On the Python side, every key still appears as a NumPy array plus a `_<key>` boolean presence mask:

- `float` -> `(num_envs,)` `float32`
- `int` -> `(num_envs,)` `int32`
- `bool` -> `(num_envs,)` `bool`
- `Vector3` -> `(num_envs, 3)` `float32`
- `Quaternion` -> `(num_envs, 4)` `float32`

Custom info is only transmitted for agents that override this method and add values.

### Receiving initialization parameters

To respond to run-level initialization data passed from Python's `UnityVectorEnv(env_parameters={...})`, read `GymVecEnv.Parameters` inside `Initialize()` or from a `PreInitialize` event subscriber:

```csharp
protected override void Initialize()
{
    var difficulty = GymVecEnv.Parameters.GetInt("difficulty", 1);
    var layout = GymVecEnv.Parameters.GetString("layout", "default");
    var windScale = GymVecEnv.Parameters.GetFloat("wind_scale", 0f);
}
```

The parameters are set as soon as the initialize request arrives: before a scene reload, `PreInitialize`, agent spawning and `GymAgent.Initialize()`. Available value types are `string`, `float` and `int`; `TryGet` tells a missing key apart from a default.

Per-episode reset data is still passed separately through Python's `reset(options={"init": ...})`.

---

## GymVecEnv

`GymVecEnv` is the static entry point to the running session. It is usable from anywhere, including before a session starts.

| Member | Description |
|---|---|
| `GymVecEnv.IsRunning` | Whether a session is running. |
| `GymVecEnv.Parameters` | Initialization parameters from Python; empty before the first initialize. |
| `GymVecEnv.Settings` | Session settings, see below. |
| `GymVecEnv.Start(backend, attachDriver)` | Starts a session yourself, see [Backends](#backends). |
| `GymVecEnv.Stop()` | Stops the session and closes the transport. |

### Key settings

Set these on `GymVecEnv.Settings` before the session starts, or with the command-line arguments listed under [Build configuration](#build-configuration).

| Setting | Default | Description |
|---|---|---|
| `PhysicsStepsPerGymStep` | `10` | Fallback physics steps per action if Python doesn't specify one. |
| `TimeoutMilliseconds` | `3000` | How long to wait for a request from Python before quitting. `0` waits forever. |
| `AllowLocalStepping` | `true` in the Editor | Whether to step agents without Python, see [Disconnected mode](#disconnected-mode-editor). |

### Execution order

The framework sets fixed execution orders internally:

| Component | Order |
|---|---|
| `FixedUpdateDriver` (hidden, ticks the session) | `-500` |
| `GymAgent` subclasses | `-50` |

Do not change these unless you have a specific reason to.

### Lifecycle events

Hook into these events for cross-cutting concerns, for example randomizing the environment layout on each reset. They are static, so subscribing works before a session exists and survives session restarts:

```csharp
void OnEnable()
{
    GymVecEnv.PreInitialize += OnPreInitialize;
    GymVecEnv.PostInitialize += OnPostInitialize;
    GymVecEnv.PreStep += OnPreStep;
    GymVecEnv.PreObservation += OnPreObservation;
    GymVecEnv.PostObservation += OnPostObservation;
    GymVecEnv.EarlyObservation += OnEarlyObservation;
    GymVecEnv.PreStepReset += OnPreStepReset;
    GymVecEnv.PostStepReset += OnPostStepReset;
    GymVecEnv.PostStep += OnPostStep;
}

void OnDisable()
{
    GymVecEnv.PreStep -= OnPreStep;
    // ...and the rest
}
```

| Event | When it fires |
|---|---|
| `PreInitialize` | After the scene is loaded and before agents are spawned during initialization. |
| `PostInitialize` | After all agents are initialized and `Initialize()` has been called. |
| `PreStep` | At the start of a step, before the physics-step loop begins. |
| `PreObservation` | Immediately before `CollectObservation` is called on all agents. |
| `PostObservation` | Immediately after observations and infos have been collected for the current reset or step. |
| `EarlyObservation` | Halfway through the physics steps, useful for mid-step state capture. |
| `PreStepReset` | After a step result has been produced, immediately before done agents are reset. |
| `PostStepReset` | Immediately after done agents have been reset at the end of a step. |
| `PostStep` | After the step is fully complete. |

During a normal connected step, the event order is:

`PreStep -> EarlyObservation -> PreObservation -> PostObservation -> PreStepReset -> PostStepReset -> PostStep`

During an explicit environment reset, only the observation events fire:

`PreObservation -> PostObservation`

These step events also fire when stepping without Python, so subscribers can use the same hooks with or without a live Python connection.

---

## Disconnected mode (Editor)

When running in the Unity Editor **without** a Python connection, the session steps the agents locally. Agents use their `inferencePolicy` ONNX model, if set, or the value returned by `ProduceDummyAction`. This lets you iterate on agent behaviour and visuals without running a Python training script. Local stepping stops as soon as Python sends an initialize request.

```csharp
// Provide a no-op or heuristic action when running without Python:
protected override AgentAction ProduceDummyAction(AgentAction dummy)
{
    dummy.Continuous[0] = 1.0f;   // always move forward
    return dummy;
}
```

---

## Backends

The session itself does not know about GameObjects. It talks to a backend through `IVecEnvBackend`, and a driver ticks it once per physics step.

| Backend | Driver | Started by |
|---|---|---|
| `GameObjectBackend`: `GymAgent` components, cloned agents or environment templates | `FixedUpdateDriver`, in `FixedUpdate` | The package, when a scene with agents loads |
| `EntitiesBackend` (proof of concept): entities with agent components, updated by your systems | `EntitiesFixedStepDriver`, in `FixedStepSimulationSystemGroup` | A `VecEnvEntitiesBootstrap` component in the scene |

The package only starts its default session when none is running. To use a backend of your own, or a `GameObjectBackend` with a custom `IEnvironmentSpawner`, call `GymVecEnv.Start` before a scene with agents loads:

```csharp
GymVecEnv.Start(new GameObjectBackend(findSpawner: () => new MySpawner()));
```

### Entities (DOTS) proof of concept

The `MKA.GymVecEnv.Entities` assembly compiles only when `com.unity.entities` 6.5.0 or newer is installed. It supports continuous observations and actions; visual observations, discrete spaces, custom info, local stepping and scene reloads are not implemented.

- Create a `VecEnvSpec` singleton with the observation and action sizes, and a `VecEnvAgentPrefab` singleton with the prefab to instantiate per agent.
- The backend adds two components to the prefab: `VecEnvAgent`, which holds the agent's `Index`, and the enableable `ResetEpisodeRequest`.
- Everything exchanged with Python lives in the `VecEnvBatches` singleton, in native arrays with one row per agent. Burst jobs read and write row `agent.Index` in parallel, and the backend copies each array to or from the session in one block.
- Put your reward and termination logic in `VecEnvEpisodeSystemGroup`, observation writing in `VecEnvObservationSystemGroup` and episode resets in `VecEnvResetSystemGroup`. The backend updates each group at the moment the session needs it, so the groups never run on their own.
- Systems that apply actions run in `FixedStepSimulationSystemGroup` before physics, like any other physics-driven system.

| `VecEnvBatches` field | Access | Contents |
|---|---|---|
| `Actions` | `ReadableRow(index)` | This step's actions |
| `Observations` | `WritableRow(index)` | Observations to send; a value stays until it is overwritten |
| `Rewards` | `[index]` | This step's reward |
| `States` | `[index]` | Set `Done` or `Truncated` to end the episode; the backend sets `Running` on reset and `Truncated` at `VecEnvSpec.MaxEpisodeSteps` |
| `EpisodeSteps` | `[index]` | Steps taken in this episode, counted by the backend |

The singleton exists once Python has initialized, so systems that use it call `state.RequireForUpdate<VecEnvBatches>()`. Use `SystemAPI.GetSingletonRW` when the job writes and `SystemAPI.GetSingleton` with a `[ReadOnly]` field when it only reads. That makes Entities order the jobs, and lets the backend wait for them before it copies:

```csharp
public void OnUpdate(ref SystemState state)
{
    var batches = SystemAPI.GetSingletonRW<VecEnvBatches>().ValueRW;
    new Observe { Observations = batches.Observations }.ScheduleParallel();
}

[BurstCompile]
private partial struct Observe : IJobEntity
{
    public AgentRows Observations;

    private void Execute(in VecEnvAgent agent, in LocalTransform transform)
    {
        var row = Observations.WritableRow(agent.Index);
        row[0] = transform.Position.x;
        row[1] = transform.Position.z;
    }
}
```

The **Entities Ball Chase** sample, importable from the Package Manager, is a complete example.

---

## Local ONNX Inference

Assign a trained ONNX model as a `ModelAsset` to the `inferencePolicy` field on your agent. The Unity Inference Engine runs the model locally; no Python process is needed.

Use the CLI tool to rename ONNX inputs if the model was exported from a framework that uses different input names than Unity expects:

```bash
pip install "unity-vecenv[onnx]"
unity-vecenv onnx-rename model.onnx model_unity.onnx --unity-defaults
```

---

## Build configuration

When building for training, not Editor play mode:

- Set **Scripting Backend** to IL2CPP for best runtime performance.
- Use **Server Build** (headless) if you pass `no_graphics=True` from Python.
- The HTTP server port defaults to `50010`. Pass `-channel <n>` on the command line or let `UnityVectorEnv` handle port selection automatically.

Command-line arguments accepted by the Unity build (keys are case-insensitive; the value is the next argument):

| Argument | Description |
|---|---|
| `-channel <n>` | HTTP server port |
| `-transport <name>` | Transport to open, by its name in `TransportRegistry` (default `http`) |
| `-timeout <ms>` | Quit when no step arrives within this time; `0` waits forever (default `3000`) |
| `-agentcount <n>` | Number of agents or environments to request, depending on scene setup |
| `-scene <name>` | Scene to load |
| `-timescale <n>` | Initial `Time.timeScale` |
| `-decisionperiod <n>` | Physics steps per step when the `StepRequest` carries none, and for stepping before a client connects (default `10`) |
| `-logfile <path>` | Player log path (Unity's own argument) |

---

## Upgrading from 0.1.9

Most agents written for 0.1.9 compile unchanged. `GymVecEnvManager` still exists as an obsolete class: `Instance` and `IsInitialized` forward the lifecycle events, the `GetInitialization...` methods, `physicsStepsPerGymStep` and `timeoutMilliseconds` to `GymVecEnv`. These parts changed:

| 0.1.9 | 0.2.0 |
|---|---|
| `AgentObservation.Continuous` and `Discrete` are arrays | They are spans over the agent's batch row, so index and copy them, but do not store them |
| `AgentObservation.VisualObservations`, `LogContinuous()` | Removed; visual sources write into the batch themselves |
| `CollectInfo(Dictionary<string, float>)` (obsolete) | Removed; override `CollectInfo(CustomInfoBuilder)` |
| `GymVecEnvManager` is a component that registers and spawns agents; `GymAgentManager` | `GameObjectBackend` with an `IEnvironmentSpawner`, see [Backends](#backends) |
