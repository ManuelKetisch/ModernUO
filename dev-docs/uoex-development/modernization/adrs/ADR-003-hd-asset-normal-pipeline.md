# ADR-003: HD Asset Pack Format, Fixed-Capacity Tiered LRU Arrays, Logical `CSprite` Lock & Normal-Map Pipeline

- **Status:** `Ratified — Option A (3/3 /advisory-board Consensus + Owner Sign-Off, 2026-11-26)`
- **Program:** Britannia HD-2D 2027 (`PRD-BRITANNIA-HD2D-2027.md`)
- **Phase / Wave / Slice:** Phase 0 · Wave 0A · `MOD-003`
- **Gated Slices:** Conditional Phase 4 `MOD-031` (Wave 4A), `MOD-032` (Wave 4C), `MOD-033` (Wave 4D) — **independent of `ADR-001b` (`MOD-029`/`MOD-030`) and gated on confirmed HD art supply**
- **Related ADRs:** `ADR-001a` (Phase 1 Renderer), `ADR-001b` (Post-Phase-1 `SDL_GPU` Metal Migration), `ADR-006` (Conditional Phase 6 Tier B Diorama — uses downsized Tier B HD-array buckets)
- **Ratified Decision:** **Option A — Target-Neutral KTX2 + BasisU/UASTC Pack Contract + Runtime Fixed-Capacity Tiered LRU Arrays (3 Logical Maps `albedo`, `_n`, `_e`) + Logical `CSprite::Width/Height` Lock + `ArtPackManifest` (`<= 1.5 GB` Hard VRAM Cap), with Panel Hardening Amendments (§3.6)**

---

## 1. Context & Verified Codebase Seams

Phase 4 optionally introduces 2×/4× high-resolution artwork with per-pixel normal (`_n`) and emissive/roughness/AO (`_e`) surface response while preserving 100% geometric compatibility with UO's `44×44` isometric tile grid, pixel-exact hit-testing, runtime VFS patching, and Apple Silicon unified-memory ceilings.

Direct verification of `crossuo/` establishes five hard technical constraints (`PRD-BRITANNIA-HD2D-2027.md` §3(h), §4.1, §5.2 `A3`, §8.1):

1. **`ArtReplacer.{h,cpp}` Uncached Probing & 16-Bit Quantization:**
   - `resolve()` in `crossuo/src/ArtReplacer.cpp` loops over 4 `subdirs` (`""`, `"gumps/"`, `"art/"`, `"land/"`) × 2 `id_stems` (decimal/hex) × 4 extensions (`.png`, `.bmp`, `.jpg`, `.jpeg`) = **up to 32 `stat()` (`fs_path_exists`) syscalls per cache miss**, intentionally never caching misses because streamed VFS/patch installs can drop files into `ExternalImages/` while the client is running.
   - `decode()` quantizes every replacement pixel down to 16-bit RGB555 (`0x8000 | uo_color32_to_16(...)`, 1-bit alpha), and `CSprite::LoadSprite32()` (`Sprite.cpp`) uploads 32-bit pixels into `TextureGPUFormat_RGBA4`. `ArtReplacer.h` also contains duplicated declarations (lines 55–68) and declares `art_replacer_decode_image32` for true 32bpp decode.
   - Only `gumps`, `art`, and `land` are hooked today (`ART_REPLACER_GUMP/ART/LAND`); `texmaps` (`UOFileReader::ReadTexture(CIndexObject &io)`), `light` (`UOFileReader::ReadLight(CIndexObject &io)`), and mobile animations (`AnimationManager.cpp`) have no override seam yet.

2. **`CSprite::Width`/`Height` & `GumpPaperdoll.cpp` Direct `m_HitMap` Indexing (`Sprite.h`, `Sprite.cpp`, `GumpPaperdoll.cpp`):**
   - `CSprite::TestHit` (`Sprite.cpp:81`) indexes `m_HitMap[(y * Width) + x]`, and `PaperdollBodyCenterX` (`GumpPaperdoll.cpp:477-497`) loops `y < sprite->Height`, `x < sprite->Width` and indexes `sprite->m_HitMap[row + x]` directly without a bounds check against `m_HitMap.size()`.
   - If a 2×/4× texture sets `CSprite::Width/Height` to physical pixels while `m_HitMap` or world layout expects logical UO pixels, `GumpPaperdoll.cpp` suffers out-of-bounds reads and `DrawLandArt`/`DrawStaticArt`/`AnimationManager` inflate world footprints 2×/4× off the `44×44` isometric grid.

3. **macOS OpenGL 4.1 Core Compression & Grow-Copy Limits (`RenderInternal.cpp`, `RenderTexture.h`, `glctx.c`):**
   - `RenderInternal.cpp` currently maintains a single dynamically growing `s_artArrayTexture` (`GL_TEXTURE_2D_ARRAY`) whose fallback grow-copy calls `webgl_CopyImageSubData()` (FBO `glFramebufferTextureLayer` + `glCopyTexSubImage3D`) when `< GL 4.3` (`has_copy_subimage == false` on macOS GL 4.1 Core).
   - **Hard OpenGL 4.1 Core failure:** `glFramebufferTextureLayer` + `glCopyTexSubImage3D` **fails with `GL_INVALID_OPERATION` on compressed BC3/DXT5 textures**, and macOS OpenGL 4.1 Core lacks `GL_KHR_texture_compression_astc_ldr` entirely (ASTC 4×4 is available only on native Metal via `ADR-001b`).
   - `glGenerateMipmap` is invalid on compressed BC3/S3TC texture arrays; mipmaps MUST be pre-baked in the asset container and uploaded per level via `glCompressedTexSubImage3D`.
   - Standard BC3 (`DXT5`) RGB565 color endpoints introduce severe quantized normal banding on tangent-space normal maps unless normal XY channels are stored in **`DXT5nm` (Alpha + Green)** and Z is reconstructed in-shader (`z = sqrt(max(0.0, 1.0 - dot(xy, xy)))`).

4. **Strict 3-Array VRAM Ceiling (`PRD` §8.1):**
   - Total Phase 4 Tier A client VRAM MUST stay **`<= 1.5 GB`** (and when Phase 6 Tier B Diorama + HD packs run concurrently, total unified memory MUST stay **`<= 2.0 GB`**).
   - Adding a 4th HD texture array (`_orm`) would push mipped Phase 4 compressed storage from `~1.07 GB` to `~1.43 GB` (leaving almost zero headroom for Retina HDR FBOs, lightmap, ImGui, and >512px sprites) and would breach the Phase 6 `<= 2.0 GB` budget.

5. **Independence from `ADR-001b` & Art-Supply Gate:**
   - `ADR-003` (`MOD-031`–`MOD-033`) MUST function identically on macOS OpenGL 4.1 Core (BC3/`DXT5nm` or `RGBA8`) AND on native `SDL_GPU` Metal (ASTC 4×4) if `ADR-001b` triggers (`MOD-029 -> MOD-031` and `MOD-032 -> MOD-029` are satisfied by `done | skipped`).
   - Execution of `MOD-031`–`MOD-033` is strictly gated on **confirmed legal HD art supply** (never committing retail or upscaled retail UO art to Git; synthetic CC0 test fixtures only in `crossuo/tests/fixtures/`).

---

## 2. Options Evaluated

### Option A — Mandatory KTX2 + BasisU/UASTC Universal Supercompression + 3 Fixed-Capacity Tiered LRU Arrays (`albedo`, `_n` in `DXT5nm`/`ASTC`, `_e`) *(Recommended)*
- **Mechanism:** Ship one portable HD pack format (**KTX2 with BasisU/UASTC** supercompression and pre-baked mipmaps), transcoded at load time via vendored `crossuo/external/basisu/` (`basisu_transcoder`, Apache-2.0, isolated CMake target behind C++14 header) to **ASTC 4×4** on Metal (`ADR-001b`) or **BC3/DXT5 (`DXT5nm` for `_n`) / `RGBA8`** on macOS GL 4.1 Core. Upload into **strictly 3 pre-allocated fixed-capacity tiered LRU `GL_TEXTURE_2D_ARRAY` buckets** (`128²`, `256²`, `512²`) with zero dynamic GPU grow-copy, logical `CSprite::Width/Height` lock, and O(1) `ArtPackManifest` directory indexing.
- **Advantages:**
  - Single portable pack format works across macOS GL 4.1 Core, macOS Metal (`SDL_GPU`), Windows DX12/GL, and Linux Vulkan/GL without shipping multi-GB per-GPU duplicate packs.
  - 4× VRAM reduction vs. uncompressed RGBA8 (1 B/texel compressed vs. 4 B/texel), keeping 3 full mipped arrays (`albedo`, `_n`, `_e`) inside `~1.07 GB` (`<= 1.5 GB` Tier A cap) and `704 MiB` (`~738 MB`) mipped in Tier B downsized mode (`<= 2.0 GB` total Tier B cap).
  - Eliminates `webgl_CopyImageSubData` `GL_INVALID_OPERATION` on macOS GL 4.1 Core and eliminates `DXT5` RGB565 normal-map banding via `DXT5nm`.
  - Clean incremental tile-by-tile adoption: stock 1× sprites default seamlessly to flat normal `(0, 0, 1)` and zero emissive.
- **Drawbacks:**
  - Adds `basisu_transcoder` (~2 files) to `crossuo/external/basisu/` (isolated static CMake target if C++17 needed, behind C++14 header).
  - Requires authoring/converting HD packs into KTX2/UASTC with pre-baked mips (verified by `crossuo/tools/hd_pack_validate.py` in `MOD-033`; PNG32 remains supported as a slow dev/fallback input transcoded or uploaded to the `RGBA8` fallback tier).

### Option B — Raw Uncompressed PNG32 Only (`stb_image` -> `GL_RGBA8`)
- **Mechanism:** Keep `stb_image.h` PNG32 loading (retiring RGB555/RGBA4 quantization), upload uncompressed `GL_RGBA8` textures into tiered arrays or individual 2D textures.
- **Advantages:**
  - Zero new vendor dependencies (`stb_image.h` already vendored); trivial art authoring workflow.
- **Drawbacks:**
  - 4× VRAM bloat (4 B/texel): a 3-array `albedo`+`_n`+`_e` pack hits `~1.01 GB` base with severely shrunken bucket capacities (`128²×1,024 + 256²×512 + 512²×128`) and **zero mipmaps**, causing heavy LRU thrashing and shimmering aliasing on zoomed 2×/4× sprites.
  - Slow CPU PNG decode + memory-bandwidth pressure on 2×/4× tile bursts during rapid travel/teleportation.
  - Still cannot support native ASTC 4×4 on Apple Silicon Metal (`ADR-001b` / Phase 6 Tier B).

### Option C — Platform-Locked ASTC-Only Packs or Dynamic Grow-Copy Texture Arrays
- **Mechanism:** Ship ASTC 4×4-only packs and/or dynamically grow texture arrays via GPU-to-GPU copy (`webgl_CopyImageSubData`) as new HD sprites load.
- **Advantages:**
  - Zero runtime BasisU transcoding CPU overhead on Metal.
- **Drawbacks:**
  - **Hard failure on macOS OpenGL 4.1 Core:** ASTC is unsupported on macOS GL 4.1 Core (violating `ADR-003` independence from `ADR-001b`), and dynamic FBO grow-copy (`webgl_CopyImageSubData`) fails with `GL_INVALID_OPERATION` on compressed textures `< GL 4.3`.
  - Forces duplicate pack builds per GPU vendor (ASTC vs. BC7/BC3) and unbounded VRAM growth without hard LRU eviction.

---

## 3. Architectural Specification & Locked Contracts (Under Option A)

### 3.1 Strictly 3 Texture Arrays & Channel Packing Contract
Phase 4 locks unambiguously to **3 paired texture arrays** (unit 1, unit 2, unit 3 — **NEVER a 4th `_orm` array**):

| Texture Unit | Suffix | Purpose | Metal (`ADR-001b`) Format | macOS GL 4.1 Core Format | Stock 1× Default |
| :--- | :--- | :--- | :--- | :--- | :--- |
| **Unit 1** | *(base)* | sRGB Albedo + Alpha (`RGBA`) | `ASTC_4x4_SRGB` (1 B/tx) | `GL_COMPRESSED_SRGB_ALPHA_S3TC_DXT5_EXT` / `GL_COMPRESSED_RGBA_S3TC_DXT5_EXT` (`0x83F3`) or `RGBA8` fallback | Stock UO sprite |
| **Unit 2** | `_n` | Tangent-Space Normal Map | `ASTC_4x4_UNORM` (1 B/tx, XY or XYZ) | **`DXT5nm`** (BC3: `X -> Alpha`, `Y -> Green`; shader reconstructs `Z = sqrt(max(0.0, 1.0 - x*x - y*y))`) or `RGBA8` fallback | Flat normal `(0, 0, 1)` |
| **Unit 3** | `_e` | Emissive RGB + Optional Scalar Roughness/AO | `ASTC_4x4_UNORM` (1 B/tx) | `GL_COMPRESSED_RGBA_S3TC_DXT5_EXT` (`0x83F3`) or `RGBA8` fallback (`RGB = emissive`, `A = optional scalar roughness/AO`, or derived from `DioramaMaterialTable` in Tier B) | `(0, 0, 0, 1)` (zero emissive) |

- **Block Padding & Unpadded UV Scaling:** Every compressed sprite uploaded into a fixed-size bucket (`128²`, `256²`, `512²`) pads its upload region up to 4×4 block alignment (with edge-clamp padding to prevent filter bleed) while setting `CRenderTexture::ArtU = physicalWidth / bucketSize` and `ArtV = physicalHeight / bucketSize` so sampling stays pixel-exact inside the unpadded rect.
- **Pre-Baked Mipmaps:** KTX2/UASTC assets MUST contain pre-baked mip chains; CrossUO uploads each mip level via `glCompressedTexSubImage3D` (or `glTexSubImage3D` on `RGBA8` fallback) and **NEVER** calls `glGenerateMipmap` on compressed arrays.

### 3.2 GL 4.1 Allocation Cascade & Fixed-Capacity Tiered LRU Buckets
- **GL 4.1 Allocation Cascade:**
  1. If optional probe `glTexStorage3D != nullptr`, allocate immutable 3D array storage (`glTexStorage3D(GL_TEXTURE_2D_ARRAY, mipLevels, internalFormat, bucketSize, bucketSize, layers)`).
  2. Otherwise, allocate each mip level explicitly via `glCompressedTexImage3D(..., nullptr)` (or `glTexImage3D` for `RGBA8` fallback), validated under `XUO_GL_VALIDATE=1`.
  3. **NEVER** use `webgl_CopyImageSubData` / FBO grow-copy on HD texture arrays.
  4. Clamp every bucket's layer count to runtime `GL_MAX_ARRAY_TEXTURE_LAYERS`.

- **Pre-Allocated Bucket Budgets & Verified VRAM Math (`PRD` §8.1):**

| Mode | `128×128` Layers | `256×256` Layers | `512×512` Layers | Texels / Array | 3 Arrays Base | 3 Arrays Mipped (×4/3) | Hard Ceiling |
| :--- | :--- | :--- | :--- | :--- | :--- | :--- | :--- |
| **Phase 4 Tier A Compressed (BC3/`DXT5nm` or ASTC 4×4, 1 B/tx)** | `2,048` | `1,536` | `512` | `268.4M` | `~805 MB` | **`~1.07 GB`** (~430 MB headroom) | `<= 1.5 GB` |
| **Phase 4 Tier A `RGBA8` Fallback (4 B/tx, base mip only)** | `1,024` | `512` | `128` | `83.9M` | **`~1.01 GB`** | *(no mip chain)* | `<= 1.5 GB` |
| **Phase 6 Tier B Downsized Compressed (when Tier B + HD active)** | `1,024` | `1,024` | `384` | `176 MiB` | `528 MiB` | **`704 MiB` (`~738 MB`)** | `<= 2.0 GB` total Tier B (`~1,571 MB`) |

- **Two Mandatory LRU Safety Invariants (`MOD-031`):**
  1. **Owner Back-Pointer / Generation Invalidation:** Every bucket slot stores an owner back-pointer (or handle + generation). On LRU eviction, the evicted `CRenderTexture`'s `ArrayLayer` is immediately reset to `-1` (and `NormalArrayLayer`/`EmissiveArrayLayer = -1`), guaranteeing zero stale layer aliasing.
  2. **Same-Frame Eviction Pinning:** Each bucket slot tracks `lastUsedFrameId`. The LRU evictor **MUST NOT** evict any slot where `lastUsedFrameId == currentFrameId`; if every slot in a bucket is pinned in the same frame, that sprite falls back cleanly to a standalone 2D texture upload for that frame (never corrupting pending batched draw calls).
- **Batching & Texture Unit Switching (`MOD-031`, `MOD-033`):** Add `TextureType_Texture2DArray` unit-1 switching in `RenderState_SetTexture` and extend `RenderBatchKey` with paired unit-1 albedo, unit-2 `_n`, and unit-3 `_e` array handles so dense scenes sustain **`<= 250` batched draw calls**. Sprites `> 512 px` upload as standalone 2D textures counted against the `<= 1.5 GB` LRU VRAM budget.

### 3.3 Logical `CSprite::Width`/`Height` Lock (`MOD-031`)
- `CSprite::Width` and `CSprite::Height` (`crossuo/src/Sprite.h`) MUST remain strictly in **logical 1× UO pixels** (e.g., `44×44` for flat land tiles), preserving:
  - `m_HitMap` sizing (`Width * Height`) and `CSprite::TestHit` (`Sprite.cpp:81`).
  - `PaperdollBodyCenterX` (`GumpPaperdoll.cpp:477-497`) direct `m_HitMap[row + x]` indexing (plus an explicit bounds guard added in `MOD-031`).
  - Isometric depth sorting, animation frame centers/sliced bands, and cull rectangles across `CrossUO.cpp`, `AnimationManager.cpp`, and `GameScreen.cpp`.
- Add separate physical metadata fields on `CSprite` / `CRenderTexture`: `int16_t PhysicalWidth`, `int16_t PhysicalHeight`, and `float TexScale` (`1.0f`, `2.0f`, `4.0f`).

### 3.4 `ArtPackManifest` Schema, Rebuild Lifecycle & Asset Hooks (`MOD-032`)
- **Pure C++14 Module (`crossuo/src/ArtPackManifest.{h,cpp}`):** Zero `stb_image`/`xuocore` link dependencies so standalone L1 unit tests (`art_replacer_test.cpp`) compile cleanly with `-std=c++14 -fno-rtti -fno-exceptions -Wshadow -Werror`.
- **Manifest Schema (`manifest.json`, validated by `crossuo/tools/hd_pack_validate.py`):**
  ```json
  {
    "schemaVersion": 1,
    "packId": "britannia-hd-pilot",
    "defaultTexScale": 2,
    "format": "ktx2-uastc",
    "entries": [
      {
        "kind": "art|land|gump|texmap|light|anim",
        "id": 1234,
        "albedo": "art/1234.ktx2",
        "normal": "art/1234_n.ktx2",
        "emissive": "art/1234_e.ktx2",
        "texScale": 2
      }
    ]
  }
  ```
- **O(1) Lookup & Live VFS/Patch Rebuild:** `ArtPackManifest` indexes all pack files and loose `ExternalImages/` entries into an in-memory map (`0` `stat()` syscalls per miss after load). `art_replacer_rebuild_manifest()` executes on `art_replacer_init()`, `art_replacer_update_root()`, and VFS patch-installer completion (`ExternalImages/` directory `mtime` check on stage transitions), evicting cached native sprites whose IDs gained or changed overrides.
- **Extended Asset Seams (`MOD-032`):** Extend `UOFileReader::ReadTexture(CIndexObject &io)` -> `ReadTexture(uint16_t id, CIndexObject &io)` and `UOFileReader::ReadLight(CIndexObject &io)` -> `ReadLight(uint16_t id, CIndexObject &io)`, hook `AnimationManager.cpp` for mobile animations, and clean up duplicated declarations in `ArtReplacer.h`.

### 3.5 Confirmed Art-Supply & Licensing Gate
- `MOD-031`–`MOD-033` remain **conditional** and may be marked `skipped` per `BACKLOG.md` §2.1 if no legally cleared HD art supply is confirmed.
- **Zero copyrighted retail UO assets or upscaled retail assets in Git:** All automated unit/integration tests use synthetic CC0 fixtures under `crossuo/tests/fixtures/` (`hd_manifest_fixture.json`).

### 3.6 Ratified Panel Hardening Amendments
1. **Target-Neutral Pack Contract vs. Revisable Runtime Bucket Policy:** Freeze **only** a target-neutral, versioned KTX2 + BasisU/UASTC pack contract (albedo sRGB + defined alpha-cutout filtering, unswizzled 2-channel linear RG normals with renormalized mips, `_e` emissive RGB + 1 optional scalar channel) — and do **not** freeze the final pack schema until a synthetic CC0 fixture spike passes on both macOS OpenGL 4.1 Core and Metal AND legal HD art supply is confirmed. Keep bucket tier capacities, `BC5` vs. `DXT5nm` runtime transcode targets, and fallback pool thresholds as revisable **runtime policy** decoupled from authored packs.
2. **9-Array Sampler & Painter-Order Batching Budget (`3 logical maps × 3 size tiers = 9 GL_TEXTURE_2D_ARRAY objects`):** Because `128²`, `256²`, and `512²` each span `albedo`/`_n`/`_e`, `MOD-031`/`MOD-033` MUST explicitly budget fragment sampler bindings (`GL_MAX_TEXTURE_IMAGE_UNITS >= 16` on Apple Silicon GL 4.1) or tier-aware batching so painter-order world draws never breach `<= 250` draw calls.
3. **Budgeted Standalone 2D Overflow (`> 128` logical px at 4×) & Clean Tier-Switch Destruction:** Count all standalone 2D overflow textures (sprites exceeding `512²` physical px, plus staging/transcode scratch and stock 1× arrays) explicitly inside the `<= 1.5 GB` Tier A LRU cap, with a budgeted 1× fallback option when overflow headroom is exhausted. When switching between Phase 4 Tier A and Phase 6 Tier B, explicitly **destroy** Tier A HD arrays before allocating Tier B downsized arrays (`704 MiB` / `~738 MB` mipped) so peak residency never spikes to `~1.81 GB`.
4. **4×4 Block-Aligned Lower Mips & Gutter-Bleed Prevention:** Sub-bucket sprites padded only to 4×4 at mip 0 can produce non-multiple-of-4 lower mips that fail `glCompressedTexSubImage3D` with `GL_INVALID_OPERATION` and bleed gutter texels. Every compressed upload MUST either pad to bucket/power-of-two alignment, re-pad per mip during staging upload, or clamp uploaded mip count to the last multiple-of-4 mip level.
5. **Format-Independent Safety, In-Flight GPU Completion & Subtree Patch Invalidation:** Land format-independent invariants first (`CSprite::Width/Height` logical lock, `GumpPaperdoll.cpp` hit-map bounds audit, compact serialized manifest index for fast cold launch). Combine same-frame pinning with in-flight GPU completion / generation checks on slot reuse, and pair `ArtPackManifest` rebuild with explicit VFS patch-completion hooks plus recursive subtree change detection (because APFS top-level `ExternalImages/` `mtime` misses subdirectory additions and in-place overwrites).

---

## 4. Rollback Plan & Reversibility

- **Per-Profile Disable:** Disabling the HD override pack (or `_n`/`_e` maps) in the CrossUO profile/config immediately reverts all rendering to 1× stock `.mul`/`.uop` sprites and logical-resolution Phase 1 HDR FBO (`MMpx`/`Sharp-Bilinear` re-enabled automatically) with zero server impact.
- **Track Independence:** Declining `ADR-003` skips `MOD-031`–`MOD-033` cleanly without blocking Phase 1, Phase 2, Phase 3, Phase 4 `ADR-001b` (`SDL_GPU`), Phase 5, or Phase 6 Tier B (`MOD-039 -> MOD-032`/`MOD-033` satisfied by `done | skipped`).

---

## 5. Advisory Board Verdicts

> **Status:** `Completed — 3/3 Delphi Consensus on Option A + Owner Ratified (2026-11-26)`  
> **Run ID:** `2026-11-26-1827-adr-003-brief` · **Execution Mode:** `tier-1-copilot-sdk-bridge` · **Mode:** `delphi` · **Rounds:** `2`

| Seat | Model / Effort | Recommendation | Confidence (1–10) | Primary Risk Named | Run ID |
| :--- | :--- | :--- | :---: | :--- | :--- |
| `advisor-1-anthropic` (`fable`) | `claude-fable-5.2` (`xhigh`) | **Option A** (land format-independent invariants now; freeze KTX2 pack schema only after CC0 fixture spike passes on both backends) | `7` | Standalone 2D overflow (`> 128` logical px at 4×) is unbudgeted and breaks batches, eating the `~430 MB` headroom shared with stock arrays and FBOs. | `2026-11-26-1827-adr-003-brief` |
| `advisor-2-openai` (`openai`) | `gpt-6.2-astra` (`xhigh`) | **Option A** (three logical material maps; keep bucket capacities as runtime policy outside the pack contract) | `8` | `512²` tier crowds for `65–128` logical px 4× sprites while `> 128` logical px overflows to standalone 2D textures, exhausting draw-call budget. | `2026-11-26-1827-adr-003-brief` |
| `advisor-3-google` (`gemini`) | `gemini-4-neon` (`high`) | **Option A** (freeze only a target-neutral versioned pack contract w/ unswizzled RG normals once art supply is confirmed; keep bucket tiers, BC5 vs `DXT5nm`, and fallbacks as runtime policy) | `8` | `3 maps × 3 tiers = 9` array textures risk sampler/painter-order batch splits `> 250` draws; sub-bucket 4×4 mip 0 padding produces non-4×4 lower mips failing `glCompressedTexSubImage3D` (`GL_INVALID_OPERATION`). | `2026-11-26-1827-adr-003-brief` |

- **Delphi Round 2 Triggered?:** Yes (3/3 consensus at `7 / 8 / 8` confidence).
- **Synthesis Notes:**
  1. *Consensus:* Unanimous 3/3 on **Option A** across all three verified providers.
  2. *Dissent / Nuances:* Shared technical refinements folded directly into §3.6: target-neutral pack contract vs. runtime bucket policy, explicit 9-array sampler/batching budget, budgeted standalone 2D overflow + destroy-before-allocate Tier A -> Tier B transitions, and 4×4 mip-chain alignment / gutter-bleed rules.
  3. *Unnamed Risk Classes Captured:* Cold-launch manifest directory-scan latency (mitigate via compact serialized manifest index); partial-pack sRGB/alpha-cutout edge seams between neighboring HD and 1× stock tiles.
  4. *Assumptions Closed:* Format-independent safety (`CSprite` lock, `GumpPaperdoll.cpp` bounds check, subtree/patch-hook `ArtPackManifest`, in-flight GPU completion) proceeds cleanly; final KTX2 pack schema freezes only after a CC0 fixture spike passes on both GL 4.1 Core and Metal and legal art supply is confirmed.
- **Owner Ratification:** **Ratified Option A with all panel hardening amendments (2026-11-26).**

---

## 6. Pre-Wave Interface Lock Gate Checklist

Signed off by Coordinator & Owner (`2026-11-26`) before Wave 0B / conditional Phase 4 (`MOD-031`–`MOD-033`):

- [x] `/advisory-board` consultation completed (`2026-11-26-1827-adr-003-brief`, 3/3 Option A) and verdicts + synthesis recorded above.
- [x] Owner explicitly ratified `ADR-003` (including the 3-logical-map ceiling, pack-contract vs. runtime-policy separation, §3.6 hardening amendments, and confirmed legal art-supply gate).
- [x] `PRD` §8.1 VRAM math (`~1.07 GB` Tier A compressed, `~1.01 GB` `RGBA8` fallback, `704 MiB` / `~738 MB` Tier B downsized) matches §3.2 verbatim, with standalone 2D overflow accounted inside `<= 1.5 GB` and destroy-before-allocate on tier switches.
- [x] `CSprite::Width/Height` logical lock, `GumpPaperdoll.cpp` bounds audit, owner `ArrayLayer = -1` invalidation, same-frame pinning + in-flight GPU completion, and 4×4 lower-mip alignment match `MOD-031` verbatim.
- [x] `ArtPackManifest` schema, subtree/VFS patch-hook rebuild with sprite eviction, and `ReadTexture(id, io)` / `ReadLight(id, io)` signature extensions match `MOD-032` verbatim.
