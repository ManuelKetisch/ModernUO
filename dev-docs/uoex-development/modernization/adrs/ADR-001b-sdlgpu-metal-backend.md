# ADR-001b: Post-Phase-1 CrossUO Native `SDL_GPU` (Metal/Vulkan/DX12) Backend Migration

- **Status:** `Ratified — Option A (3/3 /advisory-board Consensus + Owner Sign-Off, 2026-11-27)`
- **Program:** Britannia HD-2D 2027 (`PRD-BRITANNIA-HD2D-2027.md`)
- **Phase / Wave / Slices:** Phase 4 · Waves 4B–4C · `MOD-029`, `MOD-030` (prerequisite for Phase 6 `ADR-006` `MOD-039`–`MOD-043`)
- **Related ADRs:** `ADR-001a` (Phase 1 GL 4.1 Core MVP), `ADR-003` (2×/4× Normal-Mapped HD Art & 3-Array KTX2), `ADR-006` (Phase 6 Tier B PBR Diorama & `IUpscaler`)
- **Ratified Decision:** **Option A — Migrate to Native `SDL_GPU` (`XUO_RENDER=gpu|metal`), Freezing `XUO_RENDER=gl3` as Classic/Fallback Reference, with Offline Host-Compiled `.metal` Shaders (`xcrun metal`), Vendored `imgui_impl_sdlgpu3`, and Panel Hardening Invariants (§3.4)**

---

## 1. Context & Recorded Phase 1 Telemetry

Phase 1 (`MOD-007`–`MOD-014`) landed and verified the full Tier A HD-2D renderer on OpenGL 4.1 Core (`crossuo/src/Renderer/HD2DPassHost.cpp`, `ModernUO/.memory/client/hd2d-phase1-retina-telemetry-milestone.md`):
- **Apple M5 Max (`OpenGL 4.1 Metal - 91.7`, `0` GL errors):**
  - **1440p Retina:** `0.331–0.685 ms` GPU (`Sharp-Bilinear` `0.331–0.431 ms`, `MMpx` `0.403–0.626 ms`)
  - **4K Retina:** `0.433–1.139 ms` GPU (`Sharp-Bilinear` `0.476–0.848 ms`, `MMpx` `0.687–1.139 ms`)

While OpenGL 4.1 Core easily clears 60–120 FPS for Tier A HD-2D, the owner explicitly approved both **in-house 2×/4× normal-mapped HD artwork (`ADR-003`)** and **Phase 6 Tier B Hybrid 2.5D/3D PBR Diorama (`ADR-006`)**, which hit hard API limits on macOS OpenGL 4.1 Core:
1. Apple deprecated OpenGL 4.1 Core and permanently omits **compute shaders**, **storage buffers (SSBOs)**, and **indirect compute-to-draw dispatch** (all required for Phase 6 froxel volumetric fog, 100k depth-colliding GPU particles, and GPU super-resolution).
2. macOS OpenGL 4.1 Core lacks **native ASTC 4×4** texture compression (forcing BC3/`DXT5nm` fallback).
3. Vendored `crossuo/deps/sdl3-3.4.21` already builds with `SDL_GPU=ON` and `SDL_METAL=ON`, and macOS host tooling already includes `xcrun metal` and `/System/Library/Frameworks/MetalFX.framework`.

---

## 2. Options Evaluated

### Option A — Native `SDL_GPU` Backend (`XUO_RENDER=gpu|metal`) Retaining `XUO_RENDER=gl3` Fallback *(Ratified)*
- **Mechanism:** Build `src/Renderer/GPU/` (`RenderGPUDevice`, `RenderGPUExecute`, `HD2DGpuPipelines`) over CrossUO's recorded `RenderCommands.h` stream via vendored `SDL3/SDL_gpu.h`, vendor `imgui_impl_sdlgpu3.{h,cpp}` matching ImGui `1.92.9b`, and compile offline `.metal` shaders via macOS host `xcrun metal` -> `.metallib` / embedded bytecode. Freeze `XUO_RENDER=gl3` as the Classic 1997 / fallback reference and leave `xuoviewer` on `external/gfx`.
- **Advantages:** Zero new platform/swapchain libraries (SDL3 already owns window + event loop); official `imgui_impl_sdlgpu3` supports ImGui 1.92 dynamic texture atlas (`ImGuiBackendFlags_RendererHasTextures`); clean C API compatible with `-std=c++14 -fno-rtti -fno-exceptions`; unlocks native Metal compute, SSBOs, ASTC 4×4, and Phase 6 Tier B.
- **Drawbacks:** Strict pass lifecycle requires hoisting all texture/buffer copy passes outside active render passes, explicit depth/stencil load/store ops across Pass 1a/1b/1c, and maintaining `XUO_RENDER=gl3` regression parity during migration.

### Option B — Stay on OpenGL 4.1 Core Only
- **Rejected:** Permanently blocks owner-approved Phase 6 Tier B compute shaders, SSBOs, indirect GPU particles, and native ASTC 4×4 on deprecated macOS OpenGL 4.1.

### Option C — Adopt Vendored `sokol_gfx.h` (`SOKOL_METAL`)
- **Rejected:** Duplicates SDL3's existing window/swapchain lifecycle via custom Objective-C++ `CAMetalLayer` bridging, introduces a separate shader toolchain (`sokol-shdc`), lacks official ImGui 1.92 `RendererHasTextures` support matching `imgui_impl_sdlgpu3`, and narrows future portability compared to `SDL_GPU`.

---

## 3. Architectural Contract & Panel Hardening Invariants

### 3.1 Backend Selection & Fallback Discipline (`MOD-029`)
- Support `XUO_RENDER=gpu|metal` alongside `XUO_RENDER=gl3` (documented in `crossuo/docs/ENVVARS.md`), keeping `XUO_RENDER=gl3` intact as Classic / fallback reference and leaving `xuoviewer` on its existing `external/gfx` path with zero linkage regressions.
- Preserve strict `-std=c++14 -fno-rtti -fno-exceptions -Wall -Wextra -Wshadow -Werror` in CrossUO core (isolate any upstream `imgui_impl_sdlgpu3.cpp` warning suppressions to `external/gfx/CMakeLists.txt`).

### 3.2 Explicit Copy-Pass Hoisting & Render-Pass Lifecycle (`MOD-029`, `MOD-030`)
- **`SDL_GPU` Copy-Before-Render Rule:** `SDL_GPU` forbids `SDL_BeginGPUCopyPass` inside an active `SDL_GPURenderPass`. All ring vertex/index uploads, sprite/tile texture uploads, `MOD-031` tiered 3-array texture uploads (wired cleanly since `MOD-031 == done` precedes `MOD-029`), and **`ImGui_ImplSDLGPU3_PrepareDrawData`** MUST execute strictly BEFORE entering the target render pass.
- **Minimized / Null Swapchain Safety:** Guard `SDL_WaitAndAcquireGPUSwapchainTexture` for `nullptr` swapchain textures (window minimized/occluded) so `ImGui_ImplSDLGPU3_PrepareDrawData` and command-buffer submission cleanly cancel/submit without Metal validation errors.

### 3.3 Apple Silicon Depth/Stencil & Pass 1a/1b/1c Preservation (`MOD-030`)
- **Depth/Stencil Format:** Apple Silicon Metal does **not** support `D24_UNORM_S8_UINT`. Query `SDL_GPUTextureSupportsFormat` and select **`SDL_GPU_TEXTUREFORMAT_D32_FLOAT_S8_UINT`** (with clean fallback check) for the shared scene depth-stencil target.
- **Explicit Load/Store Ops:** Across Pass 1a (floors) -> Pass 1b (stencil-once directional shadows, Contact AO, depth-tested ground telegraphs, water reflections) -> Pass 1c (upright sprites/walls/mobiles) -> Post (HDR lightmap, tilt-shift DoF, Karis/tent bloom, ACES tonemap, `sharp-bilinear`/`MMpx` upscale) -> Swapchain + `ImGui_ImplSDLGPU3_RenderDrawData`: explicitly use `SDL_GPU_LOADOP_LOAD` / `SDL_GPU_STOREOP_STORE` wherever depth or stencil must persist across pass boundaries (zero unintended TBDR clears).

### 3.4 Offline `.metal` Shader Packaging & Cross-Platform Posture (`MOD-030`)
- Compile hand-written `.metal` sources (`crossuo/external/gfx/shaders/metal/hd2d_world.metal`, `hd2d_post.metal`) offline via host `xcrun metal` -> `.metallib` / embedded bytecode at CMake build time (zero runtime shader-compile stutter; verified host `xcrun metal` available).
- Follow `SDL_GPU` Metal resource-slot conventions explicitly (vertex/fragment sampler, uniform, and storage-buffer binding slots documented cleanly in `HD2DGpuPipelines.h`) so any future Vulkan/DX12 cross-compilation port can map slots deterministically.

---

## 4. Rollback Plan & Reversibility

- `XUO_RENDER=gl3` remains fully functional as an instant runtime switch (`VisualPreset=Classic` / `HD2D_Diorama` / `Gothic_Chiaroscuro` untouched on GL3).
- Zero server-side or save-format impact.

---

## 5. Advisory Board Verdicts

> **Status:** `Completed — 3/3 Unanimous Consensus on Option A + Owner Ratified (2026-11-27)`  
> **Run Dir:** `scratch/advisory-runs/2026-11-27-0718-adr-001b-brief` · **Execution Mode:** `tier-2-direct-api (fable, gemini) + tier-3-host-subagent (openai fallback due to OpenAI API HTTP 429 credit_balance_exhausted)` · **Rounds:** `1` (unanimous Option A, confidence spread `1`)

| Seat | Model | Recommendation | Confidence (1–10) | Primary Risk Named |
| :--- | :--- | :--- | :---: | :--- |
| `advisor-1-anthropic` (`fable`) | `claude-opus-5-5` (Tier 2 verified) | **Option A** (`XUO_RENDER=gpu` opt-in, keep `gl3` reference until visual parity) | `7` | GL3/GPU drift, lazy mid-frame texture uploads clashing with `SDL_GPU`'s no-copy-inside-render-pass rule, and load/store mistakes wiping stencil/depth across Pass 1a/1b/1c. |
| `advisor-2-openai` (`openai` fallback) | Host `pro` subagent (Tier 3) | **Option A** (`SDL_GPU` + `imgui_impl_sdlgpu3`, keep `gl3` Classic/fallback & `xuoviewer`) | `6` | Copy/upload pass hoisting (`PrepareDrawData`, ImGui 1.92 dynamic atlas, tiered arrays), explicit depth-stencil load/store across Pass 1a/1b/1c, and `GLuint`/`ImTextureID` coupling. |
| `advisor-3-google` (`gemini`) | `gemini-4-neon` (Tier 2 verified) | **Option A** (`SDL_GPU`, freeze `gl3` as Classic/Phase-1 fallback) | `7` | Mapping OpenGL-shaped `RenderCommands` + ImGui 1.92 dynamic atlas onto `SDL_GPU` pass boundaries, null-swapchain frames, and Apple Silicon `D32_FLOAT_S8_UINT` requirement. |

### Synthesis (4 Required Questions)
1. **Genuine consensus or anchoring?** Genuine blind 3/3 Round 1 consensus on **Option A** (`7 / 6 / 7`) across independent seats.
2. **Where does nuance/dissent sit?** Zero dissent on Option A (`SDL_GPU`). Two seats flagged macOS-only `.metal` shaders vs. cross-platform HLSL/SPIR-V and flagged `MetalFX` interop as unverified inside `SDL_GPU` — both are explicitly addressed by owner confirmation (macOS Apple Silicon primary target, native `.metal` via installed `xcrun metal` ratified) and formally resolved in `ADR-006`.
3. **Un-named risk classes captured:** CrossUO's `SelectObject` picking / `ScreenshotBuilder` readbacks must stay cleanly supported without forcing mid-render-pass GPU stalls (CPU-side hit-testing / explicit end-of-frame download transfer buffer for screenshots).
4. **Assumptions closed:** Verified `xcrun metal` and `MetalFX.framework` installed on host macOS ARM64; `MOD-031` (`ADR-003`) runs immediately before `MOD-029` so tiered 3-array uploads integrate cleanly in one pass; `D32_FLOAT_S8_UINT`, pre-render copy hoisting, null-swapchain guard, and `xuoviewer` isolation are locked in §3 above.

- **Owner Ratification:** **Approved & ratified by owner (`2026-11-27`) — Option A (`SDL_GPU` native Metal backend) with native `.metal` (`xcrun metal`) and `XUO_RENDER=gl3` fallback.**
