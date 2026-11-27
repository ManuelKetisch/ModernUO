# Phase 0 Baseline Report (`MOD-001`)

Reproducible Apple Silicon baseline captured inside `$SANDBOX_ROOT` before Phase 1 HD-2D renderer changes (`MOD-007`–`MOD-014`). This report establishes:

1. CrossUO OpenGL 4.1 Core CPU frame-time telemetry (`SDL_GetPerformanceCounter`) and deterministic `XUO_DEBUG_SCREEN` golden command-stream counts.
2. ModernUO `-p:EventLoopProfiling=true` `World.Snapshot()` on-loop save-pause distribution, which serves as the quantitative `> 15 ms` p95 trigger gate for conditional `ADR-004` / `MOD-037`.

---

## 1. Test Environment & Display Mode

| Property | Observed Value |
| --- | --- |
| **SoC / CPU** | Apple M5 Max (18 cores) |
| **System Memory** | 128 GiB unified memory |
| **OS** | macOS 27.2.1 (Build 26B131) |
| **Display** | Built-in Liquid Retina XDR Display (`3456 x 2234 Retina`, Main Display) |
| **Metal Support** | Metal 4 |
| **CrossUO GL Flavour** | `gl3 (4.1)` (OpenGL 4.1 Core) |
| **GL Version** | `4.1 Metal - 91.7` |
| **GL Vendor / Renderer** | `Apple` / `Apple M5 Max` |
| **GLSL Version** | `4.10` |
| **CrossUO Build** | Release (`$SANDBOX_ROOT/runtime/crossuo-build-hd2d/src/crossuo`, SDL 3.4.21) |
| **ModernUO Build** | Release `osx-arm64` with `-p:EventLoopProfiling=true` (isolated temp staging copy on `127.0.0.1:2594`) |

---

## 2. CrossUO L3 Telemetry & Golden Dump Baseline

### Command

```sh
export PATH="/opt/homebrew/bin:$PATH"
RUN_DIR="$(mktemp -d)"
cd "$RUN_DIR"
XUO_DEBUG_SCREEN=1 XUO_FPS_LOG=1 XUO_AUTO_QUIT=10 XUO_DUMP_FRAME=1 XUO_GL_VALIDATE=1 \
  "$SANDBOX_ROOT/runtime/crossuo-build-hd2d/src/crossuo" \
  --config "$SANDBOX_ROOT/runtime/profiles/sandbox-l3.cfg"
python3 "$SANDBOX_ROOT/crossuo/tools/renderdump.py" stats "$RUN_DIR/frame1.log"
```

### Observed High-Resolution Telemetry (`XUO_FPS_LOG=1`)

Unattended exit status: `0` (clean shutdown via `XUO_AUTO_QUIT=10`, zero `SDL_ShowMessageBox` URL-handler hang, `0` GL validation errors under `XUO_GL_VALIDATE=1`).

```text
[fps] 5026.3ms: frames=162 fps=32.2 frame avg=31.026ms p95=31.832ms max=34.009ms cpu avg=0.379ms p95=0.512ms max=2.590ms | draws=1296 uploads=1296 bytes=2455kB batches=0 batchedQuads=0
[fps] 5015.5ms: frames=162 fps=32.3 frame avg=30.960ms p95=31.699ms max=32.176ms cpu avg=0.316ms p95=0.485ms max=0.548ms | draws=1296 uploads=1296 bytes=2455kB batches=0 batchedQuads=0
```

| Metric | Window 1 (5.03 s) | Window 2 (5.02 s) | Notes |
| --- | ---: | ---: | --- |
| **Frames** | 162 | 162 | Unfocused/debug-screen paced cadence (~32.2–32.3 fps; `XUO_AUTO_LOGIN` unset) |
| **Wall Frame Avg (`frame avg`)** | `31.026 ms` | `30.960 ms` | Frame-to-frame wall period (`SDL_GetPerformanceCounter`) |
| **Wall Frame p95 (`frame p95`)** | `31.832 ms` | `31.699 ms` | Nearest-rank 95th percentile wall period |
| **Wall Frame Max (`frame max`)** | `34.009 ms` | `32.176 ms` | Window wall peak |
| **Active CPU Avg (`cpu avg`)** | `0.379 ms` | `0.316 ms` | Active `RunFrame()` CPU work excluding sleep & `SDL_GL_SwapWindow` wait |
| **Active CPU p95 (`cpu p95`)** | `0.512 ms` | `0.485 ms` | Nearest-rank 95th percentile active CPU work |
| **Active CPU Max (`cpu max`)** | `2.590 ms` | `0.548 ms` | Window active CPU peak |
| **GL Draw Calls (`draws`)** | `1296` (`8.00`/frame) | `1296` (`8.00`/frame) | Exact `162 * 8` matching 8 recorded draw commands per frame |
| **Vertex Uploads (`uploads`)** | `1296` | `1296` | `2455 kB` per 5 s window |
| **Batches (`batches`)** | `0` | `0` | Debug screen draws unbatched primitives |
| **Batched Quads (`batchedQuads`)** | `0` | `0` | Expected for `XUO_DEBUG_SCREEN` |
| **GL Validation Errors** | `0` | `0` | `XUO_GL_VALIDATE=1` |

### Golden Command-Stream Dump (`renderdump.py stats frame1.log`)

```text
  total cmds:    34
  draw calls:    8  {'DrawLineCmd': 1, 'DrawQuadCmd': 4, 'DrawCircleCmd': 1, 'DrawUntexturedQuadCmd': 2}
  texture binds: 0 (unique 0)
  fb switches:   0
  markers:       10
  setDrawMode:   3
  stencil cmds:  0
  blend cmds:    2
  viewParams:    0  clears: 1  palettes: 0
```

---

## 3. ModernUO `World.Snapshot()` Save-Pause Baseline (`ADR-004` / `MOD-037` Gate)

### Methodology

- Built `Projects/Application/Application.csproj` and `Projects/UOContent/UOContent.csproj` (`-c Release -r osx-arm64 --no-restore -p:EventLoopProfiling=true`) into an isolated temporary staging directory (`OutDir="$(mktemp -d)"`), leaving `$SANDBOX_ROOT/ModernUO/Distribution` and its `Saves/` untouched.
- Loaded the sandbox world snapshot: **193,557 items, 33,351 mobiles (226,908 total entities)** in `0.73 s`, bound exclusively to `127.0.0.1:2594` (with `autoArchive.archiveLocally=False` in the temp staging config).
- Triggered **10 consecutive world saves** via temporary staging `autosave.saveDelay=00:00:02` and measured:
  1. High-resolution wall-clock duration between `"Saving world"` and `"Saving world done"` (the synchronous on-loop `World.Snapshot()` freeze).
  2. Server-logged `Saving world done (X.XX seconds)` (2-decimal-second resolution).
  3. Off-loop `ThreadPool` `Writing world save snapshot done (X.XX seconds)` (non-blocking disk write).

### Observed `World.Snapshot()` Durations (n = 10 Saves)

| Save # | Phase | Wall-Clock `World.Snapshot()` (ms) | Server-Logged `Snapshot` (s) | Off-Loop `WriteFiles` (s) |
| ---: | --- | ---: | ---: | ---: |
| 1 | Cold (JIT + initial worker heap growth) | `44.959` | `0.04` | `0.04` |
| 2 | Warm-up (JIT tier-1 / GC) | `73.104` | `0.08` | `0.03` |
| 3 | Warm-up | `33.160` | `0.03` | `0.03` |
| 4 | Steady-state | `3.157` | `0.00` | `0.02` |
| 5 | Steady-state | `5.743` | `0.01` | `0.02` |
| 6 | Steady-state | `10.462` | `0.01` | `0.02` |
| 7 | Steady-state | `8.119` | `0.01` | `0.01` |
| 8 | Steady-state | `10.884` | `0.01` | `0.02` |
| 9 | Steady-state | `11.315` | `0.01` | `0.03` |
| 10 | Steady-state | `3.649` | `0.00` | `0.02` |

### Summary Percentiles & `ADR-004` / `MOD-037` Trigger Gate Evaluation

| Slice | n | Min (ms) | p50 (ms) | p95 (ms) | Max (ms) | Avg (ms) |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| **Steady-state warmed (`Saves 4–10`)** | 7 | `3.157` | `8.119` | **`11.315`** | `11.315` | `7.618` |
| **All saves incl. cold JIT warm-up (`Saves 1–10`)** | 10 | `3.157` | `10.462` | `73.104` | `73.104` | `20.455` |
| **Off-loop `WriteFiles` (non-blocking)** | 10 | `10.0` | `20.0` | `40.0` | `40.0` | `23.0` |

**Quantitative Gate Assessment (`World.Snapshot() > 15 ms` p95)**:
- **Steady-state p95 = `11.315 ms` (`<= 15 ms`)** on the 226,908-entity Britannia Solo world (`world.useMultithreadedSaves=True`). After the first 3 cold JIT/buffer warm-up saves (`33–73 ms`), every steady-state `World.Snapshot()` pause stays between `3.16 ms` and `11.32 ms` (well below a single 60 Hz client frame).
- **Recommendation for Phase 5 (`ADR-004` / `MOD-037`)**: The steady-state `> 15 ms` p95 trigger gate is **not tripped** at current entity count (~227k entities). `ADR-004` / `MOD-037` (which requires invasive `Projects/Server/` dirty-entity tracking) can remain **deferred/skipped** unless entity count scales significantly higher or an in-game multi-hour `[LoopStats` trace later observes steady-state `WorldSnapshot` > 15 ms p95.
