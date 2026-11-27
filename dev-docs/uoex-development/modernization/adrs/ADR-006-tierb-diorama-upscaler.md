# ADR-006: Tier B Orthographic Hybrid 2.5D/3D PBR Diorama, Offline Native `.metal` Pipeline & Zero-Patch `IUpscaler` Contract

- **Status:** `Ratified — Option B + Native .metal (3/3 Tier 1 /advisory-board Consensus + Owner Sign-Off, 2026-11-27)`
- **Program:** Britannia HD-2D 2027 (`PRD-BRITANNIA-HD2D-2027.md`)
- **Phase / Wave / Slices:** Phase 6 · Waves 6A–6D · `MOD-039`, `MOD-040`, `MOD-041`, `MOD-042`, `MOD-043` (`CrossUO`-only, zero `Projects/Server/` edits)
- **Prerequisite ADRs:** `ADR-001b` (Native `SDL_GPU` Metal backend, `MOD-029`–`MOD-030` landed), `ADR-003` (3-Array HD Art `albedo`/`_n`/`_e`, `MOD-031`–`MOD-033`)
- **Ratified Decision:** **Option B (Zero-Patch Vendored `SDL3 3.4.21` + Pure-`SDL_GPU` Compute `FSR 1.0 EASU+RCAS` + Mandatory Pre-EASU Specular/Spatial AA + Half-Res Bilateral Temporal Fog) + Shader Path 1 (Offline Native `.metal` via Host `xcrun metal`) + Un-Jittered Post-Upscale Output-Resolution Upright Sprite Compositing Behind a Temporal-Ready `IUpscaler` / `RegisterUpscalerFactory` Seam**

---

## 1. Context & Locked Constraints

Phase 6 (`MOD-039`–`MOD-043`, 100% `CrossUO`-only) builds an optional **Tier B Hybrid 2.5D/3D PBR Diorama** (`RendererTier=2`, instantly toggleable back to `0=Classic` and `1=TierA_HD2D`) atop CrossUO's orthographic camera (`glm::ortho(..., -1024, 1024)`) and native `SDL_GPU` Metal backend (`ADR-001b`). Three hard-to-reverse contracts required resolution before Wave 6A (`MOD-039`):

1. **`SDL3 3.4.21` Metal Handle Gap (`RSK-11`):** Vendored `SDL3 3.4.21` (`SDL_gpu.h` / `SDL_gpu_metal.m`) exposes **zero** public `MTLDevice`, `MTLCommandBuffer`, or `MTLTexture` handles.
2. **Offline Shader Toolchain:** Host probing confirmed macOS **`xcrun metal`** and **`MetalFX.framework`** are installed, while **`shadercross` (`SDL_shadercross`) CLI is NOT installed** (`MOD-030` already compiles native `.metal` via `xcrun metal`).
3. **Orthographic Sprite Clarity vs. Temporal Upscaling (`RSK-12`):** CrossUO renders flipbook upright 2D/HD characters, monsters, and items over orthographic terrain with `SelectObject` mouse picking, `uCircleTrans`, and instant roof/foliage cutaways (`CGameScreen::UpdateMaxDrawZ()`, `g_NoDrawRoof`, `GetMaxDrawZ()`, `ApplyTransparentFoliageToUnion()`).

---

## 2. Options Evaluated

### 2.1 Super-Resolution & SDL3 Interop (`MOD-043`)
- **Option B — Zero-Patch Vendored `SDL3 3.4.21` + Pure-`SDL_GPU` Compute `FSR 1.0 EASU+RCAS` + Pre-EASU AA + Fog-Local Temporal History *(Ratified — 3/3 Tier 1 Consensus)*:**
  - Leave `crossuo/deps/sdl3-3.4.21/src/gpu/metal/SDL_gpu_metal.m` and `include/SDL3/SDL_gpu.h` **100% untouched** (zero fork rebase cost, zero raw `MTLCommandBuffer` encoder-flush / `MTLFence` / resource-retention hazard risks).
  - Run pure-`SDL_GPU` compute **`FSR 1.0 EASU+RCAS`** on perceptual anti-aliased HDR/tonemapped world output, paired with **mandatory pre-EASU normal-derivative specular roughness AA + lightweight pure-`SDL_GPU` spatial AA (FXAA)** and **half-res bilateral temporal orthographic fog** (keeping temporal history strictly local to volumetric fog with instant reset on teleport, disocclusion, or roof cutaway!).
  - Preserve the temporal-ready **`IUpscaler`** signature (`HDR Color, Depth, 2D Motion Vectors, ReactiveMask, JitterOffset`) and **`RegisterUpscalerFactory`** seam in `UpscalerRegistry.cpp` so native `MetalFX` (or a future `FSR 2/3` port) can be plugged in cleanly later if profiling ever justifies it, while `MMpx`/Sharp-Bilinear automatically serves `RendererTier=0`/`1` and dynamic `DLSS` stub hook stays cleanly unavailable on macOS.
- **Option A — Owned Minimal SDL3 Metal Interop Patch + Native Apple `MetalFX` *(Rejected by 3/3 Tier 1 Panel)*:**
  - Introduces fragile `SDL_gpu_metal.m` internal pass-flushing, hazard-tracking, and resource-retention sync risks across resize / `RendererTier` switches, adds `OBJCXX`/`-fobjc-arc` coupling, relies on macOS 15+ for `MTLFXTemporalScaler.reactiveMaskTexture`, and forces camera jitter/temporal history onto orthographic flipbook sprites and instant roof cutaways.

### 2.2 Offline Shader Toolchain (`MOD-039`–`MOD-043`)
- **Shader Path 1 — Native `.metal` Compiled Offline via Host `xcrun metal` *(Ratified — 3/3 Tier 1 Consensus)*:**
  - Unified with `MOD-030` (`xcrun metal` -> `.metallib` / embedded bytecode via `crossuo/CMake/ShaderCross.cmake` running host `xcrun metal` cleanly with 0 warnings). Zero external `shadercross` binary installation or split-brain `.metal`/`.hlsl` maintenance.
  - Per `ORCHESTRATOR.md` §5, Phase 6 shader `owned_paths` in `$SANDBOX_ROOT/.../BACKLOG.csv` are amended from `.hlsl` to `.metal` across `MOD-039`–`MOD-043` before Wave 6A.
- **Shader Path 2 — Provision Pinned `shadercross` CLI + `.hlsl` *(Rejected)*:**
  - Uninstalled dependency producing untested `.spv` outputs while Phase 6 targets Apple Silicon Metal.

### 2.3 Upright Sprite Compositing & Depth Strategy (`MOD-039`, `MOD-040`, `MOD-043`)
- **Ratified Strategy — Un-Jittered Post-Upscale Output-Resolution Upright Sprite Compositing (with Explicit Depth-Surrogate & Foot-Plane Rules for `RSK-12`):**
  - Keep camera projection **un-jittered** (`JitterOffset = (0, 0)`), guaranteeing 100% invariant `SelectObject` mouse picking, `uCircleTrans`, and roof/foliage cutaways (`UpdateMaxDrawZ`, `g_NoDrawRoof`, `GetMaxDrawZ`, `ApplyTransparentFoliageToUnion`).
  - Render 3D extruded terrain/cliffs and curated wall/doorway/`CMultiObject` geometry into `DioramaGBuffer` (keeping `RG16F` 2D motion vectors for orthographic froxel fog reprojection and temporal-ready `IUpscaler` contract, plus `R8` reactive/sprite-mask target budget cleanly accounted within `~107 MB` @ 1440p).
  - Evaluate deferred PBR lighting + ortho sun shadow map + local torch shadow atlas + half-res bilateral temporal froxel fog + 100k compute particles on the diorama world, apply **normal-derivative specular roughness AA + pre-EASU spatial AA (FXAA)** in perceptual space, upscale world output via compute **`FSR 1.0 EASU+RCAS`**, and composite upright 2D/HD PBR-lit sprites cleanly at output resolution using nearest/foot-plane depth bias (`RSK-12`) so 1px/HD character silhouettes stay razor-sharp with zero temporal ghosting!

---

## 3. Hardened Phase 6 Engineering Invariants (Panel Amendments)

1. **Pre-EASU Anti-Aliasing Mandatory (`MOD-041` / `MOD-043`):** All 3 Tier 1 advisors independently warned that raw 1440p deferred PBR edges & normal-mapped specular highlights shimmer under `FSR 1.0 EASU+RCAS` during panning. Therefore:
   - `DeferredPbrLighting` (`deferred_pbr.metal`) MUST apply **normal-derivative specular roughness AA** (Kaplanyan/Toksvig screen-space `dfdx`/`dfdy` roughness clamping) to prevent sub-pixel specular fireflies on `_n` surfaces.
   - `UpscalerFSR` (`fsr1_easu.metal` / `fsr1_rcas.metal`) MUST run perceptual-space pre-EASU edge anti-aliasing (lightweight compute FXAA pass or integrated pre-filter) BEFORE `EASU` and tune `RCAS` conservatively (`sharpness` default `<= 0.25–0.5` stops) so 45° isometric edges stay smooth without ringing.
2. **Fog-Local Temporal History & Reset (`MOD-041`):** Half-res bilateral temporal orthographic froxel fog (`froxel_fog.metal`) uses orthographic camera-pan reprojection (`MotionVectorPass`) and MUST immediately reset/reject temporal history on teleport, zoom change, `RendererTier` toggle, or roof/foliage cutaway change (`GetMaxDrawZ()`/`g_NoDrawRoof`).
3. **Orthographic Geometry & `RSK-12` Depth Rules (`MOD-040`):**
   - `8×8` chunked `map*.mul` terrain/cliff extrusion (`<= 256 MB` VRAM LRU cache; 0 MB when `RendererTier != 2`).
   - Thin walls, doorways, arches, and `CMultiObject` player houses use curated tile-class templates or PBR-lit isometric sprite cards + proxy shadow volumes so doorways remain unobstructed.
   - Upright sprites anchor foot-plane world depth with conservative forward wall-clearance bias (`RSK-12`) against nearest/conservative upscaled terrain depth so feet/weapons never clip into slopes or leave 1–2px halos.
4. **Hard Unified-Memory Ceiling (`<= 2.0 GB`):** Downsized 3-array HD buckets (`704 MiB` / `~738 MB` mipped; strictly 3 arrays `albedo`, `_n`, `_e`) + chunk cache (`<= 256 MB`) + 1440p G-Buffer (`~107 MB`) + ortho shadows/froxels (`~110 MB`) + 100k compute particles/bloom (`~140 MB`) + upscaler/AA/swapchain/ImGui (`~220 MB`) ≈ **`~1.57 GB` (`<= 2.0 GB`)**.
5. **Post-`ADR-006` `BACKLOG.csv` Amendments Applied:**
   - `MOD-039`–`MOD-043` shader `owned_paths` switched from `.hlsl` -> `.metal` (compiled via host `xcrun metal` in `crossuo/CMake/ShaderCross.cmake`).
   - `MOD-043` `owned_paths` stripped of `crossuo/deps/sdl3-3.4.21/src/gpu/metal/SDL_gpu_metal.m`, `crossuo/deps/sdl3-3.4.21/include/SDL3/SDL_gpu.h`, and `UpscalerMetalFX.mm` (zero edits to vendored `SDL3`!).

---

## 4. Rollback Plan & Reversibility

- `modernconfig` `RendererTier` switches cleanly at runtime across `0=Classic`, `1=TierA_HD2D`, and `2=TierB_Diorama` (with 0 MB Tier B allocation when `RendererTier != 2`).
- Vendored `SDL3 3.4.21` remains 100% stock/unpatched.
- `IUpscaler` + `RegisterUpscalerFactory` leaves future `MetalFX` or `FSR 2/3` backends additive without changing Waves 6A–6C contracts.

---

## 5. Advisory Board Verdicts (Tier 1 Verified)

> **Status:** `Completed — 3/3 Unanimous Tier 1 Delphi Consensus on Option B + Native .metal + Owner Ratified (2026-11-27)`  
> **Run Dir:** `scratch/advisory-runs/2026-11-27-0732-adr-006-brief` · **Execution Mode:** `tier-1-copilot-sdk-bridge` (`$0.00`) · **Mode:** `delphi` · **Rounds:** `2` (3/3 `model_verified: true`)

| Seat | Verified Model (Effort) | Recommendation | Confidence (1–10) | Primary Risk Named |
| :--- | :--- | :--- | :---: | :--- |
| `advisor-1-anthropic` (`fable`) | `claude-fable-5.2` (`xhigh`) | **Option B + Native `.metal`** + post-upscale output-res sprites + temporal-ready `IUpscaler` | `7` | Un-antialiased 1440p deferred PBR shimmers under EASU+RCAS on 4K without specular AA + pre-EASU AA + pixel-snapped camera motion. |
| `advisor-2-openai` (`openai`) | `gpt-6.2-astra` (`xhigh`) | **Option B + Native `.metal`** + EASU+RCAS world, fog-local temporal history, unjittered output-res sprites | `7` | Terrain edges and specular highlights may shimmer during 1440p-to-4K panning without explicit pre-EASU input filtering. |
| `advisor-3-google` (`gemini`) | `gemini-4-neon` (`high`) | **Option B + Native `.metal`** + post-upscale PBR sprites + extensible `IUpscaler` | `7` | 45° isometric edges and normal-map speculars shimmer under FSR 1.0 unless specular AA + FXAA/SMAA runs pre-upscale, plus 1440p-depth vs 4K-sprite edge bias (`RSK-12`). |

### Synthesis (4 Required Questions)
1. **Genuine consensus or anchoring?** Genuine 2-round blind Delphi consensus (`7 / 7 / 7`) across all three independent frontier families (`claude-fable-5.2`, `gpt-6.2-astra`, `gemini-4-neon`) on Tier 1.
2. **Where did dissent sit?** Round 1 differed slightly on pre-upscale vs. post-upscale sprite compositing; Round 2 converged 3/3 on Option B + native `.metal` + post-upscale output-res sprites + temporal-ready `IUpscaler` + pre-EASU AA.
3. **Un-named risk classes / shared blind spot addressed:** All three seats named the exact same primary risk (un-antialiased deferred PBR input into `FSR 1.0`). Rather than ignoring it, §3 #1 mandates normal-derivative specular roughness AA in `deferred_pbr.metal` plus perceptual pre-EASU spatial AA before `EASU+RCAS`, and §3 #2 mandates fog history resets on teleport/zoom/cutaway.
4. **Assumptions closed:** Confirmed `xcrun metal` installed on host macOS ARM64; confirmed `704 MiB` (`~738 MB`) already includes mipmaps (`528 MiB * 4/3 = 704 MiB`); confirmed macOS ARM64 is the sole Phase 6 target; confirmed `SelectObject` remains un-jittered; stripped all `SDL3` patch paths from `MOD-043` in `BACKLOG.csv`.

- **Owner Ratification:** **Explicitly ratified by owner (`2026-11-27`) — Option B (zero-patch vendored `SDL3` + pure-`SDL_GPU` compute `FSR 1.0 EASU+RCAS` + pre-EASU AA) + Shader Path 1 (offline native `.metal` via `xcrun metal`).**
