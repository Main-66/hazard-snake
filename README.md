# Hazard Snake — Unity ML-Agents environment

A top-down **3D grid arena** where a snake steps one cell at a time while **continuously moving
hazards** sweep across the board. The agent is trained with PPO through Unity ML-Agents, using
only ray casts and a 4-float observation vector — no hand-coded velocities or trackers.

The environment is **generated**, not hand-assembled: every tag, layer, material, prefab and scene
comes from a one-click editor menu (`Tools > Hazard Snake > Build Everything`), so the setup cannot
drift out of sync with the scripts and can be rebuilt from a clean checkout at any time.

| | |
| --- | --- |
| **Engine** | Unity 6000.6.11f1 |
| **C# package** | `com.unity.ml-agents` 4.2.0 (Unity Inference Engine backend) |
| **Trainer** | `mlagents` 1.1.0, PyTorch 2.1.1 on Python 3.10 |
| **Policy in repo** | `Assets/Models/SnakeBrain.onnx` — v1 500,014-step PPO run (see comparison below) |

---

## Quick start

### Watch the trained policy

1. Install **Unity 6000.6.11f1** (or any 6.x version that resolves `com.unity.ml-agents` 4.2.0).
2. Open this folder as a Unity project — the first import downloads the packages.
3. Open `Assets/Scenes/SnakeArena.unity` and press **Play**.

The committed model plays immediately and needs no Python. To steer by hand instead, select
`SnakeHead` and set **Behavior Parameters > Behavior Type = Heuristic Only**, then use **W/A/S/D**
or the arrow keys.

### Train your own policy

```powershell
# one-time: build the Python 3.10 environment (~1 GB, mostly PyTorch)
.\setup-training-env.ps1

# start the trainer, then press Play in Unity when it says it is listening
.\train.ps1 -Dashboard
```

Open `Assets/Scenes/SnakeTraining.unity` (16 arenas, one shared policy) and press **Play**. The
trainer waits for the connection, then starts training on its own. TensorBoard opens at
<http://localhost:6006>; the charts to watch are `Environment/Cumulative Reward` and
`Environment/Episode Length`.

Stop with **Ctrl+C** in the trainer window. Checkpoints and the exported policy appear in
`results/<run-id>/`, and `SnakeBrain.onnx` there is ready to drop into `Assets/Models/`.

If PowerShell blocks scripts, use the `.cmd` launchers (they pass `-ExecutionPolicy Bypass`) or run
`powershell -ExecutionPolicy Bypass -File .\train.ps1 -Dashboard`.

---

## What is in this folder

| Path | Purpose |
| --- | --- |
| [`Assets/Scripts/SnakeAgent.cs`](Assets/Scripts/SnakeAgent.cs) | The agent: grid stepping, tail, food, rewards, observations, action mask, heuristic input. |
| [`Assets/Scripts/HazardMover.cs`](Assets/Scripts/HazardMover.cs) | Continuous lane-sweeping hazard. |
| [`Assets/Editor/HazardSnakeBuilder.cs`](Assets/Editor/HazardSnakeBuilder.cs) | Menu-driven generator: tags, layer, materials, prefabs and both scenes. |
| [`Assets/Training/snake_config.yaml`](Assets/Training/snake_config.yaml) | PPO configuration (v1 baseline), fixed hazard speed. |
| [`Assets/Training/snake_config_explore.yaml`](Assets/Training/snake_config_explore.yaml) | v2: higher exploration & larger batches (lr 5.0e-4, beta 1.5e-2, batch 256/4096). |
| [`Assets/Training/snake_config_deep.yaml`](Assets/Training/snake_config_deep.yaml) | v3: deeper network & longer horizon (256×3, lr 1.5e-4, beta 2.0e-3, gamma 0.995). |
| [`Assets/Training/snake_config_curriculum.yaml`](Assets/Training/snake_config_curriculum.yaml) | Same PPO config plus a `hazard_speed` curriculum. |
| [`Assets/Models/SnakeBrain.onnx`](Assets/Models/SnakeBrain.onnx) | The trained policy this repo ships (v1). |
| `results/hazard_snake_v1/`, `results/hazard_snake_v2_explore/`, `results/hazard_snake_v3_deep/` | All three 500k-step runs: ONNX models, checkpoints and TensorBoard events for side-by-side comparison. |
| [`Packages/manifest.json`](Packages/manifest.json) | Pins `com.unity.ml-agents` 4.2.0. |
| `ProjectSettings/TagManager.asset` | Pre-seeds the `Wall`, `Food`, `Tail`, `Hazard` tags and the `SnakeAgent` layer. |
| [`setup-training-env.ps1`](setup-training-env.ps1) | Builds or repairs the Python environment. |
| [`train.ps1`](train.ps1) | Wrapper around `mlagents-learn` with sensible defaults. |
| `start-training.cmd`, `resume-training.cmd` | Double-click launchers for training and for resuming the last run. |
| `tensorboard.ps1`, `start-tensorboard.cmd` | Open TensorBoard on `http://localhost:6006`. |

The training scripts are PowerShell, so the training half of this repo is Windows-only. The Unity
project itself is cross-platform.

---

## Requirements

* **Unity 6000.6.11f1** — matched by `ProjectSettings/ProjectVersion.txt`. Newer 6.x editors should
  open it; accept the upgrade prompt if asked.
* **Internet access on first open** so Unity can resolve `com.unity.ml-agents` and
  `com.unity.ai.inference`.
* **Python 3.10.1 – 3.10.12** for training. ML-Agents 1.1.0 refuses 3.11 / 3.12.
  `setup-training-env.ps1` uses the `py` launcher to build a `.venv`, or reuses a portable
  `.python310` folder if one exists next to the scripts.

---

## Building the scene

Run **Tools > Hazard Snake > Build Everything (Prefabs + Scenes)**. The menu item is idempotent —
re-run it any time. It creates:

* `Assets/Materials/*.mat` — floor, wall, food, hazard, head, tail.
* `Assets/Prefabs/TailSegment.prefab` — light-blue cube, scale 0.8, tag `Tail`, solid collider.
* `Assets/Prefabs/Arena.prefab` — the complete arena described below.
* `Assets/Scenes/SnakeArena.unity` — one arena, camera and light, for demo play.
* `Assets/Scenes/SnakeTraining.unity` — 16 arena instances in a 4x4 grid, 25 units apart.

### Arena hierarchy (what the prefab contains)

```
Arena
+-- Floor              Cube (15, 0.2, 15) at (0, -0.1, 0)
+-- Wall_North/South   Cube (17, 1, 0.6) at Z = +/-8    tag: Wall
+-- Wall_East/West     Cube (0.6, 1, 17) at X = +/-8    tag: Wall
+-- Food               Cube 0.8 at (0, 0.5, 3)          tag: Food, solid collider
+-- Hazard_X           Cube 0.85                        tag: Hazard, HazardMover (sweeps X)
+-- Hazard_Z           Cube 0.85                        tag: Hazard, HazardMover (sweeps Z)
`-- SnakeHead          Cube 0.85 at (0, 0.5, 0)         layer: SnakeAgent
    +-- BoxCollider (Is Trigger: on)
    +-- Rigidbody (Use Gravity: off, Is Kinematic: on)
    +-- SnakeAgent
    +-- BehaviorParameters  name SnakeBrain, obs 4, 1 discrete branch of 4 (up/right/down/left)
    `-- RayPerceptionSensorComponent3D
        6 rays/direction (13 rays), 150 degrees, length 14,
        detectable: Wall/Tail/Food/Hazard, observation stacks 3,
        layer mask: everything except SnakeAgent
```

The builder also creates a `SnakeAgent` layer (index 8) and excludes it from the ray mask, so the
head can never see its own collider. If layer 8 is already taken, the builder logs a warning and
falls back to all layers — still safe, because the head's collider is a trigger and sphere casts
ignore colliders they start inside.

There is deliberately **no `DecisionRequester`**: `SnakeAgent` calls `RequestDecision()` on its own
fixed grid timer (`fixedUpdatesPerMove = 5`), which keeps the snake and the hazards in a stable
speed ratio.

The committed scenes carry prefab overrides that the builder re-applies: `SnakeTraining.unity` is
all `Behavior Type = Default` with no model (ready for the trainer), and `SnakeArena.unity` is
`InferenceOnly` with this repo's model. If you train a better policy, update the arena scene's
**Model** field or re-run the builder after copying the new `.onnx` to `Assets/Models/SnakeBrain.onnx`.

---

## Manual sanity check

1. Open `Assets/Scenes/SnakeArena.unity` and press **Play**.
2. On `SnakeHead`, set **Behavior Parameters > Behavior Type = Heuristic Only**.
3. Steer with **W/A/S/D** or the arrow keys. The snake keeps moving in the last chosen direction;
   pressing the opposite direction is ignored while it has a body — standard snake rule, and the
   policy's action mask hides it too.

You should see: eating a green cube grows the tail and respawns food, hazards bounce between the
walls, and hitting a wall, your own tail or a hazard flashes the episode back to the centre.

> **Note on `Max Step`:** the builder sets `MaxStep = 1000`. ML-Agents counts *academy* steps, and
> the snake only moves once every 5 steps, so 1000 is roughly 200 grid moves. Raise it to
> 2500–5000 on the `SnakeHead` inspector for longer episodes.

---

## Training with PPO

### Python environment

The setup script downloads roughly 1 GB (PyTorch is most of it) and works around a legacy
`pypiwin32` pin in `mlagents` 1.1.0 that has no Python 3.10 wheel:

```powershell
.\setup-training-env.ps1
```

With an NVIDIA GPU you can replace the CPU build of PyTorch afterwards:

```powershell
.\.venv\Scripts\python.exe -m pip install --index-url https://download.pytorch.org/whl/cu121 torch==2.1.1
```

### Run the trainer

```powershell
.\train.ps1 -Dashboard -RunId hazard_snake_v1
```

`-Dashboard` launches TensorBoard in a second window; drop the switch to start it yourself. The
trainer waits for a connection. Open `Assets/Scenes/SnakeTraining.unity` and press **Play**;
training starts immediately with 16 arenas sharing the `SnakeBrain` policy.

The equivalent manual command, once the environment exists:

```powershell
.\.venv\Scripts\mlagents-learn.exe Assets/Training/snake_config.yaml --run-id=hazard_snake_v1
```

To continue an interrupted run, use `resume-training.cmd` or `.\train.ps1 -Resume`. A plain start
refuses to run because the run id already exists; `-ForceThis` overwrites it.

### Watch the curves

```powershell
.\tensorboard.ps1
```

Open <http://localhost:6006> and watch:

* `Environment/Cumulative Reward` — should climb from strongly negative to positive.
* `Environment/Episode Length` — a growing episode length means the snake survives longer.
* `Losses/Policy Loss`, `Losses/Value Loss` — should trend down / stabilise.
* `Policy/Entropy` — exploration strength over training.

#### Hyperparameter comparison (3 runs × 500k steps)

All three runs are committed under `results/` — run `.\tensorboard.ps1`, tick all three
runs on the left sidebar, and compare `Environment/Cumulative Reward`,
`Environment/Episode Length` and `Policy/Entropy` overlaid on the same charts.

| Run | Config | Changed vs v1 | Final steps | Final checkpoint* reward |
| --- | --- | --- | ---: | ---: |
| `hazard_snake_v1` | `snake_config.yaml` | baseline (lr 3.0e-4, beta 5.0e-3, batch 128/2048, 128×2, gamma 0.99) | 500,014 | 3.62 |
| `hazard_snake_v2_explore` | `snake_config_explore.yaml` | lr 5.0e-4, beta 1.5e-2, batch 256, buffer 4096 | 500,024 | 14.97 |
| `hazard_snake_v3_deep` | `snake_config_deep.yaml` | hidden 256, layers 3, lr 1.5e-4, beta 2.0e-3, gamma 0.995 | 500,013 | 14.05 |

\* Last checkpoint reward recorded in each run's `run_logs/training_status.json`
(smoothed mean episode reward at that checkpoint; TensorBoard shows the full curves).

The shipped demo policy (`Assets/Models/SnakeBrain.onnx`) is the v1 model — byte-identical
to `results/hazard_snake_v1/SnakeBrain.onnx`. Copy a v2/v3 `.onnx` into `Assets/Models/`
and point `SnakeArena.unity`'s **Model** field at it to demo either alternative live.

### Curriculum (optional, recommended if the snake hides in a corner)

```powershell
.\train.ps1 -Curriculum -RunId hazard_snake_curriculum
```

`SnakeAgent` reads `Academy.Instance.EnvironmentParameters.GetWithDefault("hazard_speed", 4.5f)` at
the start of each episode, so the YAML's lessons genuinely change the environment: 2.5 → 3.5 → 4.5
units/second, advancing when smoothed reward crosses the thresholds.

### Use a new model

1. Drag `results/<run-id>/SnakeBrain.onnx` into `Assets/Models/` (or anywhere under `Assets/`).
2. On `SnakeHead > Behavior Parameters`, assign it to **Model** and set **Behavior Type** to
   **Inference Only**.
3. Press Play in `SnakeArena.unity` — no Python process needed.

---

## How the environment works

**Grid stepping.** Each decision picks one of four absolute directions (0 = up/+Z, 1 = right/+X,
2 = down/−Z, 3 = left/−X) and moves the head exactly one unit, then snaps X/Z to integers. The head
never rotates, so the ray sensor and the vector observations share the arena's axes and an action
maps directly to "move that way". The tail is pure bookkeeping: grow by one segment at the old head
cell, otherwise move the last segment into the old head cell. No interpolation, no drift.

**Moving hazards.** `HazardMover.FixedUpdate` moves its block continuously and reflects at
`±(arenaHalfSize − 0.5)`. Each episode it re-randomises its lane (±2 to ±6) and direction, so the
16 arenas never see identical patterns.

**Observations.** 4 floats (food direction in arena axes, normalized distance, normalized tail
length) plus the ray sensor's `(4 tags + 2) × 13 rays × 3 stacks = 234` floats. The 3 stacked frames
are what let the network infer hazard velocity, so the environment stays Markov without hand-coded
velocity inputs.

**Rewards.** +1 for food, −1 for death, +0.02 / −0.025 for moving toward / away from food.

---

## Design notes

The implementation follows an earlier written brief but makes a few deliberate choices worth
calling out:

1. **Four-way absolute movement.** The original sketch used relative turns
   (straight / left / right), which is car-style steering. On a flat grid, absolute
   up/right/down/left is simpler to play and to learn, so the branch size is 4. The head is
   deliberately never rotated: with absolute actions, head-relative observations would be
   ambiguous. Reversing into the snake's own body is disabled via `WriteDiscreteActionMask` while
   it has a tail.
2. **Food spawning cannot silently fail.** Instead of 100 random attempts with a give-up, food is
   sampled uniformly from *all* free cells, excluding the head, the tail and the 3×3 block around
   each hazard.
3. **Arena-local directions.** Directions and distances are computed in the arena frame, so
   duplicated or moved arenas behave identically and observations match the absolute actions.
4. **One terminal per episode.** The `episodeOver` guard plus a per-physics-step flag stop a single
   collision from firing two `EndEpisode()` calls — the second would otherwise be logged against
   the freshly started episode.
5. **Ray sphere-cast radius and self-hits.** Left at the 0.5 default, rays graze neighbouring cells
   and register phantom hazard hits; it is set to 0.25, and the head sits on a dedicated
   `SnakeAgent` layer excluded from the ray mask, so it never observes itself.
6. **Hazard spawn safety.** Lanes are restricted to `|lane| ≥ 2`, so a hazard can never appear on
   the freshly reset head at (0, 0).
7. **Hazard speed is curriculum-ready.** `SnakeAgent` feeds `hazard_speed` into every `HazardMover`
   at episode start, which is what the optional curriculum YAML drives.

---

## Tuning cheat-sheet

| Symptom | Fix |
| --- | --- |
| Snake dies instantly, reward never rises | `HazardMover.speed = 2.5`, or use the curriculum config. |
| Snake learns to circle in a corner | Curriculum, or increase `retreatPenalty` magnitude to −0.05; check that `time_horizon` covers hazard cycles. |
| Episodes too short to learn anything | Raise `MaxStep` to 2500–5000 on `SnakeHead`. |
| Food rewards dominate, agent ignores hazards | Lower `foodReward` to 0.5 or raise `deathReward` magnitude. |
| Training is slow | Reduce arenas to 8, or raise `time_horizon` only after the policy is stable. |
| Hazards feel untouchable | Lower `speed` to 3.5; the snake moves 10 cells/s, hazards 4.5 units/s. |

---

## Troubleshooting

**"Tag 'Food' is not defined" / rays never see hazards.**
Tags should already exist (see `ProjectSettings/TagManager.asset`). If you deleted them, open
*Project Settings > Tags and Layers* and add `Wall`, `Food`, `Tail`, `Hazard`, then re-run
**Tools > Hazard Snake > Build Everything**.

**`InvalidOperationException` when pressing keys in Play mode.**
The project was created without an Input System package, so the legacy `Input` class is used and
*Active Input Handling* is `0` (legacy). If you later add the Input System package, set
*Project Settings > Player > Other Settings > Active Input Handling* to **Both**.

**Package resolution fails on first open.**
Unity must reach `packages.unity.com`.

**Trainer and package versions disagree.**
`Packages/manifest.json` pins `com.unity.ml-agents` **4.2.0** and the Python side is
**mlagents 1.1.0** (the latest published on PyPI). If the trainer prints a version-mismatch error,
either:
* set the manifest entry to `"com.unity.ml-agents": "4.0.3"` (release-23 line) and let Unity
  re-resolve, or
* install the Python package that matches the C# package from the corresponding GitHub release:
  `pip install "git+https://github.com/Unity-Technologies/ml-agents.git@release_23#subdirectory=ml-agents"`.

**Training never starts.**
The trainer must be running and waiting *before* you press Play. Also confirm all 16 arenas in
`SnakeTraining.unity` are on `Behavior Type = Default` and share behavior name `SnakeBrain`.

**I can still steer the snake after pressing Play, and no training logs appear.**
That is the heuristic fallback: with `Behavior Type = Default`, no connected trainer and no model,
ML-Agents lets the keyboard drive the agent. It means Unity did not connect to the trainer — almost
always because Play was pressed before `mlagents-learn` finished starting (it needs ~10 s for the
PyTorch import). Start `start-training.cmd`, wait for
`[INFO] Listening on port 5004. Start training by pressing the Play button in the Unity Editor.`,
*then* press Play. If you already pressed Play, stop and press Play again.

**`mlagents-learn` not found.**
The Python environment does not exist. Run `.\setup-training-env.ps1` from this folder.

**Console shows old errors after editing scripts.**
Focus the Unity window or press **Ctrl+R** to force a recompile.

**An arena built before the move to 4-way controls still behaves like 3 actions.**
The prefab stores the branch size, so an old `Arena.prefab` still has 3 actions while `SnakeAgent`
now expects 4. Re-run **Tools > Hazard Snake > Build Everything**.

---

## License

[Apache-2.0](LICENSE).

Third-party notice: this project depends on [Unity ML-Agents](https://github.com/Unity-Technologies/ml-agents)
(Apache-2.0), which is installed through the Unity Package Manager and is not vendored here.
