# ADR-001a: Phase 1 CrossUO Renderer Strategy (GL3 HD-2D MVP vs. `SDL_GPU`-First vs. `sokol_gfx.h`)

- **Status:** `Ratified — Option A (3/3 /advisory-board Consensus + Owner Sign-Off, 2026-11-26)`
- **Program:** Britannia HD-2D 2027 (`PRD-BRITANNIA-HD2D-2027.md`)
- **Phase / Wave / Slice:** Phase 0 · Wave 0A · `MOD-003`
- **Gated Slices:** `MOD-004` (Wave 0B), `MOD-007`–`MOD-014` (Phase 1 Waves 1A–1F)
- **Related ADRs:** `ADR-001b` (Post-Phase-1 telemetry-gated `SDL_GPU` backend migration — deferred until after `MOD-014`), `ADR-003` (HD Asset & Normal-Map Pipeline), `ADR-006` (Conditional Phase 6 Tier B Diorama & `IUpscaler` — deferred until after `ADR-001b`)
- **Ratified Decision:** **Option A — Staged OpenGL 4.1 Core HD-2D MVP (`ADR-001a`) -> Telemetry-Gated Native `SDL_GPU` (Metal / Vulkan / DX12) in Phase 4 (`ADR-001b`), with Panel Hardening Amendments (§3.5)**

---

## 1. Context & Verified Codebase Seams

Per `PRD-BRITANNIA-HD2D-2027.md` §1.3, §3(b), §4.1, and §4.1.1, Phase 1 must transform CrossUO's stock 1× Ultima Online artwork into a high-contrast *Octopath Traveler II* / *Diablo IV* HD-2D diorama (dual-mode HDR `RGBA16F` Scene FBO, 3-pass isometric world split, additive HDR lightmap, ACES filmic tone mapping, Karis/3×3 tent bloom, stencil-once directional shadows, play-plane tilt-shift DoF, animated `IsWet` water, GPU particles, `MMpx`/`Sharp-Bilinear` upscaling, and native macOS Retina HiDPI) at **>= 60 FPS on Apple Silicon 1440p/4K Retina**, while keeping **100% instant Classic 1997 fallback** and keeping CrossUO core strictly compiled with `-std=c++14 -fno-rtti -fno-exceptions -Wshadow`.

Direct verification of the `crossuo/` repository establishes the following architectural facts:

1. **Active Rendering Stack (`crossuo/CMakeLists.txt`, `crossuo/external/gfx/{gfx.h,gfx.c,glctx.c}`):**
   - `RENDER_AUTO=ON` is the default build mode (`XUO_GL_RUNTIME=1`, `USE_GLES`, `USE_GLES2=1`), probing desktop OpenGL 3.2+ Core first via `glctx_probe()` and resolving every GL entry point at runtime via `SDL_GL_GetProcAddress` (`gfx_gl_load_proc_address()` in `gfx.c`, tracking `_xuo_missing_count`).
   - On macOS ARM64, CGL serves **OpenGL 4.1 Core Profile** (frozen by Apple: no compute shaders, no SSBOs, no `glCopyImageSubData` `< GL 4.3`, no `GL_KHR_texture_compression_astc_ldr`, no `MetalFX`).
   - Dialect mismatch exists today: `gfx.h` defines `GL_SHADER_VERSION "150"` on `__APPLE__`, whereas `glctx.c` sets `s_dialect_gl3` to `"330"` with a comment stating `"overridden to 150 on Apple"` that is not applied uniformly across `XUO_GL_RUNTIME` vs. non-runtime `USE_GL3`.
   - Several GL 3.3/4.1 entry points needed for HDR FBOs, RBOs, instancing, UBOs, MRT, and compressed 3D texture uploads are not yet loaded in `gfx.{h,c}` (`glGenRenderbuffers`, `glDeleteRenderbuffers`, `glBindRenderbuffer`, `glRenderbufferStorage`, `glFramebufferRenderbuffer`, `glDepthMask`, `glUniform4f`/`glUniform4fv`, `glDrawArraysInstanced`, `glDrawElementsInstanced`, `glVertexAttribDivisor`, `glTexSubImage2D`, `glTexSubImage3D`, `glCompressedTexImage2D`, `glCompressedTexSubImage2D`, `glCompressedTexImage3D`, `glCompressedTexSubImage3D`, `glGetUniformBlockIndex`, `glUniformBlockBinding`, `glBindBufferBase`, `glDrawBuffers`, `glBlitFramebuffer`, plus optional probes `glTexStorage3D` and GPU timer queries `glGenQueries`/`glDeleteQueries`/`glBeginQuery`/`glEndQuery`/`glGetQueryObjectui64v`).

2. **Command-Stream & State-Cache Seams (`crossuo/src/Renderer/{RenderCommands.h,RenderInternal.cpp,RenderState.cpp,RenderTypes.h,RenderDebug.cpp}`):**
   - CrossUO already routes rendering through a clean typed command stream (`RenderCommands.h`: `Cmd_DrawQuad`, `Cmd_DrawLandTile`, `Cmd_SetFrameBuffer`, `Cmd_ShaderPipeline`, `Cmd_ShaderUniform`, etc.) consumed by `RenderDraw_Execute` (`RenderDraw.cpp`) and batch-merged in `RenderBatch.cpp`.
   - `RenderState.cpp` currently binds `_pProg` unconditionally inside `RenderState_SetupCachedState` and `RenderState_FlushState`, keeps function-local `static` GL caches (`cachedVAO`, `cachedVBO`, `cachedAlphaTestEnabled`, `cachedAlphaRef`), leaves `RenderState_SetShaderPipeline` commented out, caps `RENDERSTATE_SHADER_UNIFORMDATA_SIZE` at 16 bytes (insufficient for 64-byte `Mat4`), uses inconsistent `0` vs. `RENDER_SHADERPROGRAM_INVALID` sentinels (`RenderInternal.cpp`), performs a stray `glBindTexture(GL_TEXTURE_2D, fb.texture)` inside `RenderState_SetFrameBuffer()`, unconditionally generates mipmaps on `CRenderFrameBuffer::Release()`, and stores only a single static `CRenderFrameBuffer::m_OldFrameBuffer`.
   - `RenderInternal.cpp` already uses a persistent `g_drawVAO`/`g_drawVBO` (64k vertices) and `s_artArrayTexture` (`GL_TEXTURE_2D_ARRAY`).

3. **Vendored Native GPU Candidates (`crossuo/deps/sdl3-3.4.21/include/SDL3/SDL_gpu.h`, `crossuo/external/gfx/sokol_gfx.h`):**
   - **Vendored `SDL3 3.4.21`** already compiles `SDL_GPU=ON` and `SDL_METAL=ON` (`SDL_GPU_METAL=1`, `SDL_GPU_VULKAN=1`, `SDL_GPU_D3D12=1`) into `SDL3-static`, exposing graphics + compute passes (`SDL_CreateGPUDevice`, `SDL_BeginGPURenderPass`, `SDL_BeginGPUComputePass`, `SDL_DispatchGPUCompute`, indirect draw/dispatch, ASTC 4×4 on Metal). However:
     - `crossuo/external/gfx/imgui/` (Dear ImGui `1.92.9b`) does **not** yet vendor `imgui_impl_sdlgpu3.{h,cpp}`.
     - `SDL_gpu.h` requires pre-compiled backend-specific shader bytecode (`.metallib` / SPIR-V / DXIL) rather than GLSL source strings, and exposes **zero** raw `MTLDevice`/`MTLCommandBuffer`/`MTLTexture` handles.
     - Zero `crossuo/src/Renderer/GPU/` backend code exists today; replacing GL3 up front requires porting the entire classic world/gump/ImGui/launcher/asset-viewer draw path (`RenderCommands.h`, `immediateMode` in `Main.cpp`, `ui.cpp`) before any HD-2D visual feature can run.
   - **Vendored `sokol_gfx.h`** (`crossuo/external/gfx/sokol_gfx.h`) is currently compiled with `SOKOL_DUMMY_BACKEND` under `XUO_GL_RUNTIME` (unused by the game renderer). It supports `SOKOL_GLCORE33` and `SOKOL_METAL`, does not manage swapchains/contexts or provide a unified shader language (`sokol-shdc` required), and lacks the modern compute-shader/SSBO/indirect-dispatch/Vulkan/DX12 ceiling needed for Phase 6 Tier B Diorama (`PRD` §3(b), §4.1.1).

---

## 2. Options Evaluated

### Option A — Staged GL3 HD-2D MVP (`ADR-001a`) -> Native `SDL_GPU` in Phase 4 (`ADR-001b`) *(Recommended)*
- **Mechanism:** Repair and harden CrossUO's existing OpenGL 4.1 Core (`XUO_GL_RUNTIME`) loader and state cache in Wave 0B (`MOD-004`), then deliver the full Phase 1 HD-2D visual pipeline (`MOD-007`–`MOD-014`) directly on GL 4.1 Core using logical-resolution `GL_RGBA16F` Scene FBO + additive HDR lightmap FBO + `#version 330 core` GLSL shaders behind `HD2DPassHost` and `RenderCommands.h`. After Phase 1 completes, use recorded Apple Silicon 1440p/4K Retina telemetry (`XUO_FPS_LOG=1`, `XUO_GPU_TIMER=1`) to ratify `ADR-001b` and migrate onto native `SDL_GPU` (Metal/Vulkan/DX12) in Phase 4 (`MOD-029`/`MOD-030`), unlocking compute shaders, ASTC 4×4, and optional Phase 6 Tier B Diorama (`MOD-039`–`MOD-043`).
- **Advantages:**
  - Fastest, lowest-risk path to a playable Phase 1 HD-2D milestone: zero rewrite of classic world/gump/launcher/asset-viewer/ImGui GL3 plumbing before Wave 1A.
  - Preserves exact Wave 0B–Wave 1F DAG and file ownership (`MOD-004`, `MOD-007`–`MOD-014`) with zero backlog re-scoping.
  - De-risks the art direction (*Octopath Traveler II* / *Diablo IV* chiaroscuro, 3-pass isometric world split, Pass 1b telegraph/shadow depth bias, Retina HiDPI coordinate mapping) before committing to a full `SDL_GPU` device + offline shader port.
  - Produces real empirical 1440p/4K Retina GPU/CPU baselines to inform `ADR-001b`.
  - GL3 remains intact as a battle-tested runtime fallback (`XUO_RENDER=gl3` and `VisualPreset=Classic`) even after `SDL_GPU` lands in Phase 4.
- **Drawbacks:**
  - Phase 1 HD-2D shaders are authored in GLSL 330 core and later ported to `.metal` (via offline `xcrun metal` in `MOD-030`) if `ADR-001b` triggers — creating bounded dual-shader maintenance during transition (~8 post/world shaders).
  - Phase 1 cannot use compute shaders, ASTC 4×4, or `MetalFX` (must wait until Phase 4 `SDL_GPU` / Phase 6 `ADR-006`).
  - Must work around macOS OpenGL 4.1 Core quirks (`< GL 4.3`, no `CopyImageSubData`, no ASTC, FBO/state-cache hygiene).

### Option B — `SDL_GPU`-First Immediately in Phase 1
- **Mechanism:** Skip `MOD-004`'s GL3 expansion (keep GL3 untouched as Classic-only fallback), immediately build `crossuo/src/Renderer/GPU/` (`SDL_GPUDevice`, Metal swapchain, command executor over `RenderCommands.h`), vendor `imgui_impl_sdlgpu3.{h,cpp}`, and stand up offline `.metal` / `SDL_shadercross` shader compilation before Wave 1A, implementing all Phase 1 HD-2D passes (`MOD-007`–`MOD-014`) directly on `SDL_GPU`.
- **Advantages:**
  - Single modern shader path (zero GLSL-to-Metal port in Phase 4); immediate native Metal performance, ASTC 4×4, and compute-shader headroom on Apple Silicon from Phase 1.
  - Eliminates macOS OpenGL 4.1 Core deprecation/quirk tax on all new HD-2D passes.
- **Drawbacks:**
  - Front-loads high-risk infrastructure (`MOD-029` + `MOD-030` + `imgui_impl_sdlgpu3` + `immediateMode` + `xuoviewer`/launcher coexistence + offline shader pipeline) onto the critical path *before* a single HD-2D visual effect ships.
  - **Requires mandatory Phase 0/1/4 backlog and wave DAG re-scoping** before Wave 0B begins (pulling `MOD-029`/`MOD-030` ahead of `MOD-007`–`MOD-014` and retiring/reshaping `MOD-004`).
  - Delays owner visual review of art direction (lighting, ACES chiaroscuro, 3-pass split, DoF, Retina HiDPI) until the full backend rewrite stabilizes.
  - Still requires maintaining Classic GL3 fallback or porting 100% of legacy draw commands (`DrawCharacterSitting`, `DrawLandTile`, `DrawShadow`, `DrawCircle`, `GetFrameBufferPixelsCmd`, `XUO_DUMP_FRAME`) on day 1 before Phase 1 can run.

### Option C — Vendored `sokol_gfx.h` (`SOKOL_GLCORE33` + `SOKOL_METAL`)
- **Mechanism:** Enable CrossUO's already-vendored `crossuo/external/gfx/sokol_gfx.h` behind `RenderCommands.h` for Tier A HD-2D on macOS Metal + GLCore33.
- **Advantages:**
  - Single-header C library already present in `crossuo/external/gfx/`; clean immutable pipeline-object design with Metal and GL3.3 backends.
- **Drawbacks:**
  - Dead-end for Tier B (Phase 6): the vendored `sokol_gfx.h` lacks the compute-shader / SSBO / indirect-dispatch / cross-platform Vulkan+DX12+Metal ceiling that vendored `SDL3 3.4.21` (`SDL_GPU`) already compiles in-tree, and PRD §3(b)/§4.1.1 explicitly rule out expanding `sokol_gfx.h` for Tier B.
  - Requires separate Objective-C++ Metal swapchain/drawable plumbing (`MTKView`/CAMetalLayer) outside SDL3's window lifecycle and introduces an external `sokol-shdc` shader toolchain plus custom ImGui backend glue, duplicating work that `SDL_GPU` + `imgui_impl_sdlgpu3` handles natively.
  - Higher total lifetime cost than Option A or Option B if Tier B or native `SDL_GPU` is ever adopted.

---

## 3. Architectural Specification & Locked Contracts (Under Option A)

If Option A is ratified, the following contracts lock for Wave 0B (`MOD-004`) and Phase 1 (`MOD-007`–`MOD-014`):

### 3.1 GL 4.1 Core Proc Loader & Dialect Hygiene (`MOD-004`)
1. **Required `_xuo_gl*` Proc Registrations (`crossuo/external/gfx/gfx.{h,c}`):**
   - Framebuffer/RBO & MRT: `glGenRenderbuffers`, `glDeleteRenderbuffers`, `glBindRenderbuffer`, `glRenderbufferStorage`, `glFramebufferRenderbuffer`, `glDrawBuffers`, `glBlitFramebuffer`.
   - State & Uniforms: `glDepthMask`, `glUniform4f`, `glUniform4fv`, `glGetUniformBlockIndex`, `glUniformBlockBinding`, `glBindBufferBase`.
   - Instancing: `glDrawArraysInstanced`, `glDrawElementsInstanced`, `glVertexAttribDivisor`.
   - Texture / Compressed Array Uploads: `glTexSubImage2D`, `glTexSubImage3D`, `glCompressedTexImage2D`, `glCompressedTexSubImage2D`, `glCompressedTexImage3D`, `glCompressedTexSubImage3D`.
   - Missing Constant Guard: `#ifndef GL_COMPRESSED_RGBA_S3TC_DXT5_EXT` -> `#define GL_COMPRESSED_RGBA_S3TC_DXT5_EXT 0x83F3` (absent from vendored `glcorearb.h`).
2. **Optional Non-Fatal Probes (must NOT increment `_xuo_missing_count` on ES3):**
   - `glTexStorage3D` (for GL 4.1 / ARB_texture_storage allocation cascade in `ADR-003`).
   - GPU timer queries (`XUO_GPU_TIMER=1`): `glGenQueries`, `glDeleteQueries`, `glBeginQuery`, `glEndQuery`, `glGetQueryObjectui64v`.
3. **Shader Dialect Unification (`glctx.c` + `gfx.h`):**
   - Standardize desktop GL 3.2+/4.1 Core shaders on `#version 330 core` consistently across `XUO_GL_RUNTIME` and non-runtime `USE_GL3` (eliminating macOS `"150"` vs. `"330"` drift), while preserving `#version 300 es` for `GLCTX_FLAVOR_GLES3`.

### 3.2 `RenderState` & `RenderFrameBuffer` Defect Remediation (`MOD-004`)
- Widen `RENDER_MAX_SHADERPIPELINE_UNIFORM` and `RENDERSTATE_MAX_SHADER_UNIFORM` to `16`.
- Widen `RENDERSTATE_SHADER_UNIFORMDATA_SIZE` (`RenderTypes.h`) from `4 * sizeof(uint32_t)` (16 B) to `16 * sizeof(float)` (64 B for `Mat4`), copying `Mat4` via `memcpy(cmd.value.data, ...)`.
- Insert `Float1..4` and `Mat4` **before** `ShaderUniformType_Float1V` (`VariableFirst`); update `Render_ShaderUniformTypeToSize` (`RenderInternal.cpp`) and `s_uniformTypeAsStr`/`ShaderUniformValueAsString` (`RenderDebug.cpp`) with matching `static_assert` guards.
- Harmonize `0` vs. `RENDER_SHADERPROGRAM_INVALID` sentinels; guard `RenderState_SetupCachedState` and `_pProg` uniform uploads whenever a custom `ShaderPipeline` is active; restore `_pProg` in `RenderState_DisableShaderPipeline`; fix `<=` assert and track `state->currentProgram` across `SetShaderPipeline`/`SetViewParams`/`FlushState`.
- Lift function-local static caches in `RenderState.cpp` and add `RenderState_InvalidateCache()` so external/custom passes never desync cached GL state.
- Remove the stray `glBindTexture(GL_TEXTURE_2D, fb.texture)` inside `RenderState_SetFrameBuffer()` (eliminates FBO attachment feedback loops and `state->texture` desync).
- Replace static `CRenderFrameBuffer::m_OldFrameBuffer` with an explicit FBO stack / per-instance previous-FBO save + viewport restoration, and make `CRenderFrameBuffer::Release()` mipmap generation opt-in (`TextureType_Texture2D` default).
- Add `TextureGPUFormat_RGBA8` and `TextureGPUFormat_RGBA16F` + `GL_DEPTH24_STENCIL8` RBO attachment support.

### 3.3 Backend-Agnostic `HD2DPassHost` & 3-Pass World Split Seam (`MOD-007`)
All Phase 1 effects (`MOD-008`–`MOD-014`) and Phase 3 ground telegraphs (`MOD-024`) bind strictly to the locked `HD2DPassHost` C++14 seam (`BACKLOG.md` §1.2) rather than ad-hoc raw GL calls in `GameScreen.cpp`:
- **Pre-Pass Hoist:** Extract `AddLight` and `HD2DShadowCaster` ahead of Pass 1b over `m_RenderList`.
- **3-Pass Split:**
  - **Pass 1a:** `CLandObject` + flat floor statics `(IsSurface() || IsBackground()) && GetStaticHeight() == 0 && !IsRoof() && !IsBridge() && !IsFoliage() && !IsWall()`, recording per-tile `HD2DPass1aSurface { tileX, tileY, surfaceZ, maxPass1aPriorityZ, screenCornerY[4] }`.
  - **Pass 1b:** Ground telegraphs (`MOD-024`) + stencil-once directional shadows & contact AO (`MOD-010`) via `HD2DPassHost_RegisterPass1b(fn)` with `glDepthMask(GL_FALSE)` + `DepthFunc_LessOrEqual`, filtered by `|telegraph.z - surfaceZ| <= 12`, at `g_WorldObjectDepth = (float(tileX + tileY) - worldDepthRef) + (127.0f + maxPass1aPriorityZ) * 0.01f + 0.002f`.
  - **Pass 1c:** Upright statics (`GetStaticHeight() > 0`), walls, roofs, bridges, foliage, mobiles, and translucent FX.
- **Dual-Mode HDR Scene FBO Sizing:** Logical-art resolution in Phase 1 (exact 1:1 texel neighborhoods for `MMpx`/`Sharp-Bilinear` and 4K GL3 fillrate budget, with `RenderState_SetPixelScale` tracking active-target scale); physical-Retina resolution when Phase 4 2×/4× HD packs are active (`MMpx` disabled).
- **World-UI Hoist & Ghost Composite:** `m_ObjectHandlesList`, `g_NewTargetSystem.Draw()`, `g_TargetGump.Draw()`, and `g_AttackTargetGump.Draw()` execute after HDR post-processing; `g_GrayedPixels` / `deathScreenTimer` composites cleanly as a desaturated ghost tint in the final blit.

### 3.4 Deferred `ADR-001b` Telemetry Trigger & Quantitative Criteria
`ADR-001b` (Phase 4 native `SDL_GPU` Metal/Vulkan/DX12 migration: `MOD-029`/`MOD-030`) is explicitly **not** decided here. After `MOD-014` closes Phase 1, `ADR-001b` triggers if **any** of the following quantitative or product criteria holds on target Apple Silicon hardware:
- Phase 1 HD-2D GPU pass time exceeds **`10.0 ms`** @ 1440p Retina or **`12.5 ms`** @ 4K Retina (corroborated across `XUO_GPU_TIMER=1`, wall frame timing, and Metal HUD).
- Sustained frame rate drops below **`60 FPS`** (`p95 > 16.6 ms`) in dense town/dungeon scenes or exhibits unresolvable GL-over-Metal PSO compilation stutters.
- Owner opts into native-only features (Phase 6 Tier B Diorama `ADR-006`, compute shaders, or native ASTC 4×4).

### 3.5 Ratified Panel Hardening Amendments & Verified `MOD-001` Hardware Anchor
1. **`SDL_GPU`-Shaped `HD2DPassHost` Seam From Day One (`MOD-004`, `MOD-007`–`MOD-014`):** All Phase 1 passes MUST declare explicit render-pass boundaries, explicit FBO attachment load/store and depth/stencil lifetimes, packed UBO/struct uniform blocks (rather than leaky per-name GL uniform idioms or implicit mutable GL state), and explicit clip-space / Y-flip handling so Phase 4's `SDL_GPU` migration remains an executor + ~8-shader port rather than a renderer rewrite. Handle macOS window-resize and Retina/external-4K display-hotplug FBO reallocations deterministically, and preserve cross-platform `#if defined(USE_GL3) || defined(USE_GLES)` guards.
2. **Wave 0B / Post-`MOD-004` On-Device Performance & Startup PSO Warm-Up Gate:** Add explicit startup shader warm-up draws covering active FBO/blend permutations so Apple's OpenGL 4.1-over-Metal layer does not stall lazily compiling Metal PSOs during live preset toggles or first combat encounter. Validate `XUO_GPU_TIMER=1` reliability on Apple Silicon TBDR hardware in `MOD-004` (corroborating against `SDL_GetPerformanceCounter` wall/CPU timing and Metal HUD).
3. **Verified `MOD-001` Baseline Anchor (`baselines/phase0-baseline.md`):** Recorded on Apple M5 Max (18 cores, 128 GiB unified memory, macOS 27.2.1, Metal 4, OpenGL `4.1 Metal - 91.7`, Liquid Retina XDR `3456 × 2234`): active `RunFrame()` CPU work = **`0.316 ms` avg / `0.485 ms` p95 / `0.548 ms` max** (Window 2; Window 1 `0.379 ms` avg / `0.512 ms` p95), `0` GL validation errors under `XUO_GL_VALIDATE=1`, `34` golden commands / `8` draws (`renderdump.py stats frame1.log`).

---

## 4. Performance, Compatibility & Risk Posture

| Constraint / Metric | Target (Phase 1 GL3 MVP) | Verification |
| :--- | :--- | :--- |
| **Sustained FPS (1440p & 4K Retina)** | >= 60 FPS (`<= 16.6 ms` total) | `XUO_AUTO_LOGIN=... XUO_FPS_LOG=1 XUO_AUTO_QUIT=30` |
| **GPU Pass Budget** | `<= 10.0 ms` @ 1440p · `<= 12.5 ms` @ 4K | `XUO_GPU_TIMER=1` + Metal HUD corroboration |
| **CPU Frame Submit Budget** | `<= 4.5 ms` p99 | `SDL_GetPerformanceCounter` in `RenderFrameStats` |
| **World Draw Calls** | `<= 350` batched draws + `<= 8` post passes | `XUO_FPS_LOG=1` (`drawCalls`, `batchFlushes`) |
| **Client VRAM Footprint** | `<= 512 MB` (stock art + logical-res HDR FBOs) | `XUO_TRACK_TEXTURES=1` / Activity Monitor |
| **GL Validation** | `0` `glGetError` failures; `0` missing required procs | `XUO_GL_VALIDATE=1` + `renderdump.py stats frame1.log` |
| **Compiler Invariant** | `-std=c++14 -fno-rtti -fno-exceptions -Wshadow` | `cmake --build ... --target crossuo` |

---

## 5. Rollback Plan & Reversibility

- **Instant Runtime Classic Toggle:** Setting `VisualPreset=Classic` (or Phase 6 `RendererTier=0`) in `ModernConfig.ini` bypasses the HDR Scene FBO, additive lightmap, post-processing passes, and 3-pass split completely, restoring single-pass Classic 1997 rendering with zero server restart and <= ±2% frame-time variance vs. `MOD-001` baseline.
- **HiDPI Rollback:** Setting `RetinaHiDpi=false` in `ModernConfig.ini` disables `SDL_WINDOW_HIGH_PIXEL_DENSITY` on `CGameWindow::Create` on client restart.
- **Architectural Reversibility:** Keeping all Phase 1 passes decoupled behind `HD2DPassHost` and `RenderCommands.h` preserves a clean Phase 4 migration path to `SDL_GPU` (`ADR-001b`) without rewriting gameplay, `GameScreen.cpp` split logic, or HUD code.

---

## 6. Advisory Board Verdicts

> **Status:** `Completed — 3/3 Delphi Consensus on Option A + Owner Ratified (2026-11-26)`  
> **Run ID:** `2026-11-26-1822-adr-001a-brief` · **Execution Mode:** `tier-1-copilot-sdk-bridge` · **Mode:** `delphi` · **Rounds:** `2`

| Seat | Model / Effort | Recommendation | Confidence (1–10) | Primary Risk Named | Run ID |
| :--- | :--- | :--- | :---: | :--- | :--- |
| `advisor-1-anthropic` (`fable`) | `claude-fable-5.2` (`xhigh`) | **Option A** (with `SDL_GPU`-shaped seam from day one, Wave 0B perf/stutter test, and written `ADR-001b` triggers) | `7` | Phase 1 GL idioms (implicit pass boundaries, ad-hoc state, per-name uniforms, GL depth/Y conventions) accumulate across 9 waves and turn Phase 4 into a rewrite. | `2026-11-26-1822-adr-001a-brief` |
| `advisor-2-openai` (`openai`) | `gpt-6.2-astra` (`xhigh`) | **Option A** (with on-device perf gate after `MOD-004` before Phase 1 fans out; migrate in Phase 4 only on measured limit or native-only feature) | `7` | Typed command stream still leaks implicit GL state (stencil contents, FBO switches), forcing Phase 4 to reconstruct behavior instead of porting an executor + 8 shaders. | `2026-11-26-1822-adr-001a-brief` |
| `advisor-3-google` (`gemini`) | `gemini-4-neon` (`high`) | **Option A** (enforcing `SDL_GPU`-compatible pass/resource boundaries in `HD2DPassHost` and Wave 0B macOS GL-over-Metal perf + shader warm-up check) | `7` | Autonomous waves encode leaky OpenGL idioms in `HD2DPassHost` and Phase 1 passes, turning Phase 4's `SDL_GPU` migration into a full rewrite. | `2026-11-26-1822-adr-001a-brief` |

- **Delphi Round 2 Triggered?:** Yes (Round 2 resolved Round 1 divergence into genuine 3/3 consensus at `7 / 7 / 7` confidence).
- **Synthesis Notes:**
  1. *Consensus:* Unanimous 3/3 on **Option A** across three independent providers (zero Wave 0B backlog re-scoping required).
  2. *Dissent / Nuances:* Zero option-level dissent in Round 2; all three converged on the exact same three guardrails folded into §3.4–§3.5 (`SDL_GPU`-shaped `HD2DPassHost`, Wave 0B/post-`MOD-004` on-device perf & PSO warm-up gate, quantitative `ADR-001b` triggers).
  3. *Unnamed Risk Classes Captured:* macOS window-resize / Retina-to-external-4K display-hotplug FBO reallocation races; autonomous agent drift on cross-platform `#if defined(USE_GL3) || defined(USE_GLES)` guards.
  4. *Assumptions Closed:* Verified target hardware (`MOD-001` on Apple M5 Max, GL `4.1 Metal - 91.7`: `0.316 ms` active CPU avg, `0` GL errors).
- **Owner Ratification:** **Ratified Option A with all panel hardening amendments (2026-11-26).**

---

## 7. Pre-Wave Interface Lock Gate Checklist

Signed off by Coordinator & Owner (`2026-11-26`) before Wave 0B (`MOD-004`) begins:

- [x] `/advisory-board` consultation completed (`2026-11-26-1822-adr-001a-brief`, 3/3 Option A) and verdicts + synthesis recorded above.
- [x] Owner explicitly ratified Option A + §3.4–§3.5 hardening amendments (no Wave 0B/Phase 1/Phase 4 backlog DAG re-scoping required).
- [x] `BACKLOG.md` §1.2 (`HD2DPassHost` callbacks, `HD2DShadowCaster`, `HD2DPass1aSurface`, Pass 1b `g_WorldObjectDepth` formula, dual-mode FBO sizing) matches ratified `ADR-001a` verbatim.
- [x] `MOD-004` required/optional GL proc list, `RENDERSTATE_SHADER_UNIFORMDATA_SIZE = 64 B`, and `#version 330 core` dialect rule match ratified `ADR-001a` verbatim.
- [x] Classic toggle (`VisualPreset=Classic`) and `RetinaHiDpi=false` rollback invariants confirmed.
