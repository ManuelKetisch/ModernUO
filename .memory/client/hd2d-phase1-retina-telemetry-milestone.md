---
title: Phase 1 HD-2D Retina 1440p and 4K GL4.1 telemetry stays near 1 ms
feature: client
type: baseline
status: verified
verified: 2026-11-27
---

Phase 1 (`MOD-007` through `MOD-014`) completed on Apple M5 Max (`OpenGL 4.1 Metal - 91.7`) with `0` GL errors across `Classic`, `HD2D_Diorama`, and `Gothic_Chiaroscuro`. Measured GPU budgets under `XUO_GPU_TIMER=1 XUO_GL_VALIDATE=1`: 32-light additive HDR lightmap `0.012–0.014 ms` (1 draw), stencil-once shadows + contact AO (2 draws), animated water + masked reflections `0.097–0.127 ms`, 1,000 weather/spell particles `0.013–0.014 ms` (2 draws), and full DoF/Haze + Karis/Tent Bloom + ACES + Upscale pipeline at 1440p (`1280x720 -> 2560x1440`) `0.331–0.685 ms` (`Sharp-Bilinear` `0.331–0.431 ms`, `MMpx` `0.403–0.626 ms`) and at 4K Retina (`1920x1080 -> 3840x2160`) `0.433–1.139 ms` (`Sharp-Bilinear` `0.476–0.848 ms`, `MMpx` `0.687–1.139 ms`) — well below the `16.6 ms` 60 FPS and `8.3 ms` 120 FPS budgets, informing the optional post-Phase-1 `ADR-001b` Metal migration decision.

- [HD-2D pass host and warm-up telemetry](../../../crossuo/src/Renderer/HD2DPassHost.cpp)
- [Crisp pixel-art upscaling module](../../../crossuo/external/gfx/hd2d_upscale.c)
- [ADR-001a Phase 1 renderer decision](../../dev-docs/uoex-development/modernization/adrs/ADR-001a-phase1-renderer.md)
