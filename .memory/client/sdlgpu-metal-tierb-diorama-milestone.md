---
title: Native SDL_GPU Metal and Tier B 3D PBR Diorama run zero-patch with 0 validation errors
feature: client
type: baseline
status: verified
verified: 2026-11-27
---

Phases 4 and 6 (`MOD-029` through `MOD-033`, `MOD-039` through `MOD-043`) completed on Apple M5 Max under `MTL_DEBUG_LAYER=1` with `0` Metal validation errors, `0` edits to vendored `SDL3 3.4.21` (`ADR-006` Option B), and `0` `xuoviewer` coupling. Native `XUO_RENDER=gpu` runs Tier A HD-2D + 3-channel `_n`/`_e` PBR lighting + KTX2/ASTC 4x4/BC3 HD art (`MOD-031`–`MOD-033`) at `0.260–0.292 ms` CPU avg (`-16.9%` avg / `-65.0%` max spike vs GL 4.1), while Tier B (`RendererTier=2`) adds a lazy `7`-target `29 B/px` G-Buffer (`106.91 MB` @ 1440p), `8x8` procedural diorama mesh builder (`<= 256 MB` LRU), texel-snapped ortho sun + dual-paraboloid torch shadows, aspect-derived ortho froxel fog (`63.05 MB` combined Shadow+Froxel @ 1440p, instant history reset on teleport/zoom/cutaway), 100k indirect compute particles (`6.99 MiB`, `0` per-tick heap allocs), Cook-Torrance GGX PBR with `dfdx`/`dfdy` specular roughness AA, and pure-`SDL_GPU` compute `FSR 1.0` Pre-AA/EASU/RCAS (`0.380–0.395 ms` CPU avg; `1,476.11 MB <= 2,000 MB` worst-case 4K budget; `0 B` allocated when `RendererTier != 2` or on login/menu screens).

- [Tier B pipeline and GPU host](../../../crossuo/src/Renderer/GPU/HD2DGpuPipelines.cpp)
- [Offline native Metal shader pipeline](../../../crossuo/CMake/ShaderCross.cmake)
- [ADR-001b native SDL_GPU Metal backend](../../dev-docs/uoex-development/modernization/adrs/ADR-001b-sdlgpu-metal-backend.md)
- [ADR-006 Tier B diorama and Option B upscaler](../../dev-docs/uoex-development/modernization/adrs/ADR-006-tierb-diorama-upscaler.md)
