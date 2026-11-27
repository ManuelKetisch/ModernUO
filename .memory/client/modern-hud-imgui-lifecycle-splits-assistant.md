---
title: Modern HUD splits ImGui lifecycle from Assistant enablement
feature: client
type: invariant
status: verified
verified: 2026-11-26
---

`AssistantWindow.cpp` splits `s_imguiInitialized` from `s_assistantInitialized` so `ModernHudHost` renders independently of `AssistantEnabled`, while full host teardown (`AssistantWindow_Shutdown`) keeps ImGui alive only when `AssetViewer_IsWindowOpen()`. `modernconfig.cpp` stays pure C++14 stdlib, and `AssetTextureKey::PartialHue` defaults to `true` alongside `uo_hue_apply_rgba32`.

- [AssistantWindow host lifecycle](../../../crossuo/src/Assistant/AssistantWindow.cpp)
- [Pure-stdlib ModernConfig](../../../crossuo/src/Assistant/core/modernconfig.cpp)
- [Hued thumbnail cache](../../../crossuo/src/AssetViewer/AssetTextureCache.h)
