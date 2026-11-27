---
title: Phase 0 World.Snapshot p95 stays below the ADR-004 trigger gate
feature: local-shard
type: evidence
status: verified
verified: 2026-11-26
---

Steady-state ModernUO `World.Snapshot()` on Apple M5 Max across 226,908 entities measured `8.119 ms` p50 and `11.315 ms` p95 (`<= 15 ms`), so conditional `ADR-004`/`MOD-037` dirty-tracking persistence is not triggered. CrossUO `XUO_FPS_LOG=1` separates wall frame period from active CPU submit time (`0.316 ms` avg, `0.485 ms` p95 on `XUO_DEBUG_SCREEN=1`).

- [Phase 0 baseline report](../../dev-docs/uoex-development/modernization/baselines/phase0-baseline.md)
- [CrossUO diagnostic env vars](../../../crossuo/docs/ENVVARS.md)
