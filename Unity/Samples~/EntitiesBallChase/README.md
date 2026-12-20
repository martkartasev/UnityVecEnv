# Entities Ball Chase

A minimal environment for the Entities backend. Each agent is a Unity Physics sphere that is pushed by a 2D action towards a random target in its own arena.

| | |
|---|---|
| Observations | 4 floats: offset to the target (x, z), velocity (x, z), all normalized |
| Actions | 2 floats in [-1, 1]: push along x and z |
| Reward | `-0.01 × distance` each step, `+1` when the ball reaches the target |
| Episode end | Terminated on reaching the target, truncated after 500 steps (set on `BallChaseSetup`) |

The target is not drawn. Its position is only visible to the agent through the observation.

## Requirements

- `com.unity.entities`, `com.unity.entities.graphics` and `com.unity.physics`, version 6.5.0 or newer. The sample assembly compiles only when all three are installed.
- A material that works with Entities Graphics in your render pipeline, such as the pipeline's default Lit material.

## Scene setup

1. Import the sample from the Package Manager.
2. In a new scene, create a GameObject with two components:
   - `BallChaseSetup`: assign a sphere mesh and the material. Optionally change the default agent count and the episode length.
   - `VecEnvEntitiesBootstrap`: starts the GymVecEnv session with the Entities backend.
3. Arenas are 14 units apart, 10 per row, starting at the origin. Place the camera above them, for example at (30, 40, -10) looking down.
4. Press Play. Unity waits for Python on the default port.

## Python

```python
from unity_vecenv import UnityVectorEnv

env = UnityVectorEnv(start_process=False, port=50010, num_envs=16)
observations, infos = env.reset(seed=0)
for _ in range(1000):
    observations, rewards, terminated, truncated, infos = env.step(env.action_space.sample())
env.close()
```

## How it maps onto the backend

| System | Group | Runs when |
|---|---|---|
| `BallChaseActionSystem` | `FixedStepSimulationSystemGroup`, before physics | Every physics step |
| `BallChaseEpisodeSystem` | `VecEnvEpisodeSystemGroup` | Rewards are collected |
| `BallChaseObservationSystem` | `VecEnvObservationSystemGroup` | Observations are collected |
| `BallChaseResetSystem` | `VecEnvResetSystemGroup` | Agents with an enabled `ResetEpisodeRequest` are reset |

The first three schedule Burst jobs that read or write the agent's row in the `VecEnvBatches` singleton. `EntitiesBackend` updates the matching group, waits for its jobs and copies the whole array to the session at once. It counts episode steps and applies the truncation limit from `VecEnvSpec` itself.
