# ADR-002: Canonical `0xF0 0xB0` Extension Wire Protocol, Capability Negotiation, `0x06` Enum Tables & Security Contract

- **Status:** `Ratified — Option A (3/3 /advisory-board Consensus + Owner Sign-Off, 2026-11-26)`
- **Program:** Britannia HD-2D 2027 (`PRD-BRITANNIA-HD2D-2027.md`)
- **Phase / Wave / Slice:** Phase 0 · Wave 0A · `MOD-003`
- **Gated Slices:** `MOD-005`, `MOD-006` (Wave 0B), `MOD-022`–`MOD-028` (Phase 3), `MOD-036` (Phase 5)
- **Related ADRs:** `ADR-005` (Data-Driven Content & `TraitStore` forward-compat stat IDs)
- **Ratified Decision:** **Option A — Single Multiplexed `0xF0 0xB0` Subcommand (`AssistantProtocol` / `KrriosClientSpecial`) with Strict Capability Negotiation, Revoke-Only `0x02 Welcome`, Global Inbound Violation Guard, Shared Golden Byte Vectors, Locked `0x06` Enum Tables & Truncation/OPL Fallback Rules (§4–§5)**

---

## 1. Context & Verified Codebase Seams

Stock Ultima Online packets (`0x0B` damage, `0xC8` update range, `0xD6` OPL capped at `MaxArgumentLength = 504` chars / ~1,008 B UTF-16LE per property argument, `0xDF` buffs) cannot carry structured cast bars, authoritative cooldowns, shader-rendered ground AoE telegraphs, lossless custom item stat snapshots, organizational bank stash-tab metadata, rich elemental/crit combat telemetry, level-1 pet tactical directives, or instanced dungeon progress.

Direct verification across both repositories confirms the exact existing packet seams (`PRD-BRITANNIA-HD2D-2027.md` §3(c), §4.2, §4.3, §5.4):

1. **ModernUO Server (`ModernUO/Projects/UOContent/Assistants/AssistantProtocol.cs`, `Projects/Server/Events/EventSink.cs`):**
   - `AssistantProtocol` registers packet `0xF0` at `[CallPriority(10)]` via `ProtocolExtensions<AssistantsProtocolInfo>.Register(...)` and exposes:
     ```csharp
     public static unsafe void Register(int cmd, bool ingame, delegate*<NetState, SpanReader, void> onReceive)
     ```
   - Subcommand `0xB0` is completely unclaimed (only `0x00`/`0x01`, outbound `0xFE`, and inbound `0xFF` in `AssistantHandler.cs` are used historically for assistant negotiation and MapUO party locations), so `MOD-005` can register `0xB0` at `[CallPriority(11)]` with `ingame: true` while staying **100% `[UOContent-only]`** with zero edits to `AssistantProtocol.cs` or `Projects/Server/`.
   - `EventSink.BeforeDisconnected` (`Projects/Server/Events/EventSink.cs`) has exact signature `public static event Action<Mobile> BeforeDisconnected;`, firing while `m.NetState` is still reachable (guarded via `if (m.NetState is { } ns)`), enabling proactive cleanup of `ConditionalWeakTable<NetState, ModernClientCaps>`.
   - `PlayerLoginEvent` fires synchronously on the same tick as `0x55 LoginComplete` *before* any post-login client handshake (`0x01 Hello -> 0x02 Welcome`) completes; therefore reconnect/initial protocol pushes (`0x09 PetDirective`, `0x0A InstanceStatus`) MUST execute from a post-`Welcome` hook (`ModernProtocolRouter.RegisterNegotiatedHandler`) rather than `PlayerLoginEvent`.
2. **CrossUO Client (`crossuo/src/Managers/PacketManager.cpp`, `crossuo/src/Managers/ConnectionManager.cpp`, `crossuo/src/EquipmentCompare.h`, `crossuo/src/PaperdollSlots_rules.h`):**
   - `PacketManager.cpp` already dispatches `0xF0` (`PACKET_VARIABLE_SIZE`) in `PACKET_HANDLER(KrriosClientSpecial)` handling `type == 0xFE`, `0x00`, `0x01` and safely ignoring unrecognized subcommands via the outer packet length (`uint8_t *end = Start + Size`).
   - `PACKET_HANDLER(LoginComplete)` (`0x55`) provides the exact post-login trigger to initiate `0x01 Hello`.
   - `EquipmentCompare.h` (`ParsedEquipmentStats`, `EquipCategory`, `UpgradeVerdict`) and `PaperdollSlots_rules.h` (`IsPaperdollEquipmentLayer`, 6 rings `OL_RING`..`OL_RING_6`, 2 earrings, 2 bracelets `OL_BRACELET`/`OL_BRACELET_2`) already define the exact client-side equipment slots and parsed stat model, matching ModernUO's `AosAttribute`, `AosWeaponAttribute`, `AosArmorAttribute`, `AosElementAttribute` (`AOS.cs`), and `Layer` (`Layer.cs`).

---

## 2. Options Evaluated

### Option A — Single Multiplexed `0xF0 0xB0` Subcommand (`AssistantProtocol` / `KrriosClientSpecial`) *(Recommended)*
- **Mechanism:** Claim one subcommand (`0xB0`) under `0xF0` with a unified 5-byte envelope `[0xF0][u16 len][0xB0][u8 op][payload]`, client-initiated single-handshake capability negotiation (`0x01 Hello` -> `0x02 Welcome`), 9-bit `u64` capability bitmask, 10 canonical opcodes (`0x01`–`0x0A`), locked `0x06` enum tables, asymmetric payload caps (`<= 512 B` inbound / `<= 4096 B` outbound), and per-opcode token-bucket rate limits.
- **Advantages:**
  - 100% `[UOContent-only]` registration via existing `AssistantProtocol.Register` at `[CallPriority(11)]` (`ingame: true`), zero `Projects/Server/` edits, zero `AssistantProtocol.cs` edits.
  - 100% stock-client wire compatibility: stock UO, ClassicUO, and un-negotiated CrossUO clients never initiate `0x01 Hello` and receive zero `0xF0 0xB0` frames; proxies/assistants already recognize `0xF0` variable-length framing.
  - Single framing/authZ/rate-limit choke point in `ModernProtocolRouter` (C#) and pure zero-dependency `ModernProtocol.{h,cpp}` (C++14).
  - Forward-compatible: unknown opcodes or unknown `statId` values skip cleanly using outer `u16 len`.
- **Drawbacks:**
  - Shares the `0xF0` top-level packet ID with legacy Razor/Assistant subcommands (`0x00`, `0x01`, outbound `0xFE`, inbound `0xFF`), requiring strict subcommand isolation (`0xB0` only) and `ingame: true` enforcement.
  - Binary framing requires exact big-endian C#/C++ layout parity enforced by the Pre-Wave Interface Lock Gate and cross-fork unit tests.

### Option B — Multiple Top-Level Subcommands Under `0xF1` (`FreeshardProtocol`) or `0xFC` (`CrossMessages`)
- **Mechanism:** Register features on `0xF1` (`FreeshardProtocol`) or allocate custom top-level packet `0xFC`.
- **Advantages:**
  - Avoids sharing `0xF0` with Razor/Assistant traffic.
- **Drawbacks:**
  - `0xF1` is whitelisted as a **pre-login info packet** (`IncomingPackets.IsInfoPacket`) shared with UOGateway status queries—exposing gameplay RPCs on a pre-login carrier widens the unauthenticated attack surface.
  - `0xFC` is non-standard across UO proxies, ClassicUO, and packet loggers, risking disconnects or desyncs when third-party tools inspect the stream.

### Option C — JSON-over-`0xF0 0xB0` Text Payloads Instead of Compact Binary Framing
- **Mechanism:** Carry UTF-8 JSON objects inside `[0xF0][u16 len][0xB0][u8 op][json_utf8]` instead of fixed binary fields and locked numeric enum tables.
- **Advantages:**
  - Self-describing fields; easier ad-hoc schema additions without updating enum tables.
- **Drawbacks:**
  - Violates ModernUO's 0 B/tick hot-path GC allocation budget (`PRD` §8.2) during combat (`0x03`, `0x04`, `0x05`, `0x08`) and introduces JSON parsing CPU/memory overhead and DoS complexity on untrusted inbound frames.
  - Inflates per-client combat bandwidth 3–5× (threatening the `<= 8 KB/s` active combat budget) and weakens deterministic static bounds checking (`<= 512 B` in / `<= 4096 B` out).

---

## 3. Canonical Wire Specification (Locked Under Option A)

### 3.1 Envelope Framing & Byte Order
All multi-byte integer fields are **big-endian** (standard UO network byte order). All spatial distances use **`tiles * 16` fixed-point (`u16`)**, all angles/arcs use **degrees `0..359` (`u16`, `0° = +X` East, clockwise in UO Y-down world space)**, and all durations use **`u32` milliseconds**.

```text
Offset  Size  Type   Field
------  ----  -----  ------------------------------------------------------------
0       1     u8     0xF0 (AssistantProtocol / KrriosClientSpecial packet ID)
1       2     u16    len  (Total packet byte length = 5 + payloadBytes, big-endian)
3       1     u8     0xB0 (Britannia HD-2D multiplexed subcommand ID)
4       1     u8     op   (Canonical opcode 0x01..0x0A)
5       N     bytes  payload (N = len - 5; inbound N <= 512, outbound N <= 4096)
```

- **Protocol Version:** Initial `clientProtoVer = 1`. Negotiated **once** in `0x01 Hello` / `0x02 Welcome`; no redundant per-frame version byte.
- **Minimum Frame Length:** `len >= 5`. Any frame with `len < 5`, `len - 5 > 512` (inbound), or truncated payload relative to opcode schema is dropped immediately with a throttled `LogFactory` warning.

### 3.2 Locked `u64` Capability Bitmask (`requestedCapFlags` / `enabledCapFlags`)

`enabledCapFlags = requestedCapFlags & serverEnabledCapFlags`. Reserved bits (`9..63`) MUST be set to `0` by sender and masked off by receiver.

| Bit | Mask | Constant Name | Associated Opcode / Feature | Server Scope |
| :--- | :--- | :--- | :--- | :--- |
| `0` | `1ULL << 0` (`0x0001`) | `Cap_CastBar` | `0x03 CastBar` | `[UOContent-only]` |
| `1` | `1ULL << 1` (`0x0002`) | `Cap_Cooldown` | `0x04 Cooldown` | `[UOContent-only]` |
| `2` | `1ULL << 2` (`0x0004`) | `Cap_GroundTelegraph` | `0x05 GroundTelegraph` | `[UOContent-only]` |
| `3` | `1ULL << 3` (`0x0008`) | `Cap_StructuredTooltip` | `0x06 StructuredItemTooltip` | `[UOContent-only]` |
| `4` | `1ULL << 4` (`0x0010`) | `Cap_StashTabs` | `0x07 StashTabSync` | `[UOContent-only]` |
| `5` | `1ULL << 5` (`0x0020`) | `Cap_CombatEvent` | `0x08 CombatEvent` | `[UOContent-only]` |
| `6` | `1ULL << 6` (`0x0040`) | `Cap_PetDirective` | `0x09 PetDirective` | `[UOContent-only]` |
| `7` | `1ULL << 7` (`0x0080`) | `Cap_InstanceStatus` | `0x0A InstanceStatus` | `[UOContent-only]` |
| `8` | `1ULL << 8` (`0x0100`) | `Cap_DynamicViewRange` | `0xC8` > 18 tiles (conditional `MOD-028`) | `[Requires Projects/Server/ Approval]` |
| `9..63` | — | *Reserved* | Must be `0` in `v1` | — |

### 3.3 Exact Opcode Registry & Field-by-Field Byte Layouts (`0x01`–`0x0A`)

All sizes below are **payload bytes** (`len = 5 + payloadBytes`), matching `BACKLOG.md` §1.1 and `PRD-BRITANNIA-HD2D-2027.md` §5.4 verbatim.

#### `0x01 Hello` (Client -> Server, 11 B payload, `len = 16`)
| Offset | Type | Field | Notes |
| :--- | :--- | :--- | :--- |
| `0` | `u16` | `clientProtoVer` | Must be `1` for v1; server clamps `negotiatedProtoVer = min(clientProtoVer, 1)`. Reject/ignore if `0`. |
| `2` | `u64` | `requestedCapFlags` | Client-supported capability bitmask (§3.2). |
| `10` | `u8` | `requestedViewRange` | Desired visual view range (`18` default; clamped to `[5..Core.GlobalMaxViewRange]` if `MOD-028` enabled, else `18`). |

- **Idempotency:** Single-handshake per `NetState`. Repeated `0x01 Hello` frames on an already-negotiated `NetState` do NOT reallocate `ModernClientCaps` or re-fire `RegisterNegotiatedHandler`; server either ignores or re-emits the locked `0x02 Welcome` (rate-limited).

#### `0x02 Welcome` (Server -> Client, 11 B payload, `len = 16`)
| Offset | Type | Field | Notes |
| :--- | :--- | :--- | :--- |
| `0` | `u16` | `negotiatedProtoVer` | `1` (or `0` if incompatible — client disables modern extensions). |
| `2` | `u64` | `enabledCapFlags` | Intersection `requestedCapFlags & serverEnabledCapFlags`. |
| `10` | `u8` | `maxViewRange` | Authoritative ceiling (`18` unless `Cap_DynamicViewRange` enabled, up to `28`). |

- Immediately after queueing `0x02 Welcome`, `ModernProtocolRouter` invokes every registered `RegisterNegotiatedHandler(ulong capBit, Action<NetState, ModernClientCaps> callback)` whose `capBit` is set in `enabledCapFlags`.

#### `0x03 CastBar` (Server -> Client, 16 B payload, `len = 21`, gated by `Cap_CastBar`)
| Offset | Type | Field | Notes |
| :--- | :--- | :--- | :--- |
| `0` | `u32` | `casterSerial` | Serial of casting player or NPC/boss (sent to self + nearby negotiated clients via `GetClientsInRange`). |
| `4` | `u8` | `state` | `0=Start`, `1=Update`, `2=Finish`, `3=Interrupt`. |
| `5` | `u16` | `spellId` | ModernUO `SpellRegistry` ID. |
| `7` | `u32` | `remainingMs` | Milliseconds remaining until cast completion (`0` on `Finish`/`Interrupt`). |
| `11` | `u32` | `totalDurationMs` | Total cast duration in milliseconds. |
| `15` | `u8` | `flags` | `bit 0 = interruptible`, `bit 1 = channeled`, `bits 2..7 = 0`. |

#### `0x04 Cooldown` (Server -> Client, 11 B payload, `len = 16`, gated by `Cap_Cooldown`)
| Offset | Type | Field | Notes |
| :--- | :--- | :--- | :--- |
| `0` | `u8` | `category` | `0=Spell`, `1=Potion`, `2=Bandage` *(reserved/optional)*, `3=Skill` *(reserved/optional)*, `4=Ability`. |
| `1` | `u16` | `actionId` | Category-scoped ID (spell ID, potion type ID, weapon ability / special move ID). |
| `3` | `u32` | `remainingMs` | Milliseconds remaining (`0` clears active cooldown). |
| `7` | `u32` | `totalDurationMs` | Full cooldown duration in milliseconds. |

#### `0x05 GroundTelegraph` (Server -> Client, 28 B payload, `len = 33`, gated by `Cap_GroundTelegraph`)
| Offset | Type | Field | Notes |
| :--- | :--- | :--- | :--- |
| `0` | `u32` | `telegraphId` | Monotonic instance ID per active `TelegraphZone`. |
| `4` | `u8` | `action` | `0=Spawn`, `1=Update`, `2=Cancel`, `3=Detonate`. |
| `5` | `u8` | `shape` | `0=Circle`, `1=Cone`, `2=Line`, `3=Ring`. |
| `6` | `u8` | `dangerType` | `0=Damage`, `1=Lethal`, `2=Interrupt`, `3=Heal`. |
| `7` | `i16` | `worldX` | Origin tile X in UO world coordinates. |
| `9` | `i16` | `worldY` | Origin tile Y in UO world coordinates. |
| `11` | `i8` | `worldZ` | Origin tile Z elevation (Pass 1b filters `\|telegraph.z - surfaceZ\| <= 12`). |
| `12` | `u16` | `primaryRadiusFx16` | Radius (Circle/Cone/Ring outer) or length (Line) in `1/16` tiles. |
| `14` | `u16` | `secondaryParamFx16` | `0` for Circle/Cone; inner radius for `Ring`; half-width for `Line` (in `1/16` tiles). |
| `16` | `u16` | `angleDeg` | Orientation `0..359` (`0° = +X` East, clockwise in UO Y-down world space). |
| `18` | `u16` | `arcDeg` | Cone full sweep angle `0..360` (`0` for non-cone shapes). |
| `20` | `u32` | `remainingMs` | Milliseconds remaining until detonation (`0` on `Cancel`/`Detonate`). |
| `24` | `u32` | `totalDurationMs` | Full telegraph windup duration in milliseconds. |

#### `0x06 StructuredItemTooltip` (Bidirectional `C <-> S`, gated by `Cap_StructuredTooltip`)
- **Client -> Server `Request` (4 B payload, `len = 9`, rate limit `<= 10/s`):**
  | Offset | Type | Field | Notes |
  | :--- | :--- | :--- | :--- |
  | `0` | `u32` | `itemSerial` | Target `Item.Serial`. Server enforces `from.CanSee(item)` + range/container ownership authZ before replying. |

- **Server -> Client `Snapshot` (`16 + 10 * statCount` B payload, `statCount <= 64`, max `656 B <= 4096 B`):**
  | Offset | Type | Field | Notes |
  | :--- | :--- | :--- | :--- |
  | `0` | `u32` | `itemSerial` | Target `Item.Serial`. |
  | `4` | `u32` | `revisionSeq` | Monotonic per-item snapshot sequence; invalidates client cache even if stock `0xD6` `oplHash` is unchanged. |
  | `8` | `u32` | `oplHash` | Stock `ObjectPropertyList.Hash` for cross-check against `0xD6`. |
  | `12` | `u8` | `slotKind` | Locked `TooltipSlotKind` enum (§3.4.1). |
  | `13` | `u8` | `rarity` | Locked `TooltipRarity` enum (§3.4.2). |
  | `14` | `u16` | `statCount` | Number of stat tuples (`0..64`; server truncates/caps at `64`). |
  | `16 + 10*i` | `u16` | `stat[i].statId` | Locked `TooltipStatId` enum (§3.4.3). |
  | `18 + 10*i` | `i32` | `stat[i].value` | Primary signed stat value (semantics defined per `statId`). |
  | `22 + 10*i` | `i32` | `stat[i].maxValue` | Secondary bound/max/cliloc value (`0` when single-value stat). |

#### `0x07 StashTabSync` (Bidirectional `C <-> S`, metadata-only, rate limit `<= 4/s`, gated by `Cap_StashTabs`)
*Security invariant:* **Zero custom item-move RPCs.** All item pickups/drops inside `BankTabBag : Container` execute exclusively through stock UO `0x07`/`0x08`/`0x3C` and canonical `Container.TryDropItem`. Every mutating subOp (`0x03`, `0x04`, `0x05`) requires `from.BankBox?.Opened == true` (plus `BankBox` capacity check on `CreateTab`, empty check on `DeleteTab`); any rejection denies the mutation, sends player feedback, and pushes a fresh `0x02 Snapshot` resync.

- **`subOp = 0x01 RequestSnapshot` (C -> S, 1 B payload):** `(u8 subOp=0x01)`.
- **`subOp = 0x02 Snapshot` (S -> C, `6 + sum(10 + nameLen)` B, `tabCount <= 16`, `nameLen <= 32`, max `678 B <= 4096 B`):**
  `(u8 subOp=0x02, u32 bankBoxSerial, u8 tabCount [<=16], [tabCount * (u8 tabIndex, u32 containerSerial, u16 iconId, u16 hue, u8 nameLen [<=32], utf8[nameLen])])`.
- **`subOp = 0x03 CreateTab` (C -> S, `6 + nameLen` B, max `38 B <= 512 B`):**
  `(u8 subOp=0x03, u16 iconId, u16 hue, u8 nameLen [<=32], utf8[nameLen])`.
- **`subOp = 0x04 UpdateTab` (C -> S, `7 + nameLen` B, max `39 B <= 512 B`):**
  `(u8 subOp=0x04, u8 tabIndex, u16 iconId, u16 hue, u8 nameLen [<=32], utf8[nameLen])`.
- **`subOp = 0x05 DeleteTab` (C -> S, 2 B payload):**
  `(u8 subOp=0x05, u8 tabIndex)` — succeeds only if the `BankTabBag` is empty.
- UTF-8 validation: Server strips/rejects control chars (`< 0x20`, `0x7F`) and invalid UTF-8 sequences; `nameLen` strictly `0..32` bytes.

#### `0x08 CombatEvent` (Server -> Client, 20 B payload, `len = 25`, gated by `Cap_CombatEvent`)
| Offset | Type | Field | Notes |
| :--- | :--- | :--- | :--- |
| `0` | `u32` | `eventSeq` | Monotonic per-connection combat event sequence. |
| `4` | `u32` | `sourceSerial` | Attacker/healer serial (`0` for environmental/system). |
| `8` | `u32` | `targetSerial` | Recipient serial. |
| `12` | `i32` | `amount` | Final post-mitigation damage/heal magnitude (`0` for Miss/Immune/Interrupt). |
| `16` | `u8` | `eventType` | `0=Damage`, `1=Heal`, `2=Crit`, `3=Resist`, `4=Miss`, `5=Block`, `6=Immune`, `7=Interrupt`. |
| `17` | `u8` | `element` | `0=Physical`, `1=Fire`, `2=Cold`, `3=Poison`, `4=Energy`, `5=Direct`. |
| `18` | `u16` | `flags` | `bit 0 = petOwned`, `bit 1 = dot`, `bit 2 = overkill`, `bits 3..15 = 0`. |

#### `0x09 PetDirective` (Bidirectional `C <-> S`, 10 B payload, `len = 15`, rate limit `<= 6/s`, gated by `Cap_PetDirective`)
| Offset | Type | Field | Notes |
| :--- | :--- | :--- | :--- |
| `0` | `u32` | `petSerial` | Target `BaseCreature.Serial`. |
| `4` | `u8` | `directive` | `0=Aggressive`, `1=Defensive`, `2=Passive`, `3=DodgeTelegraph`, `4=TauntHold`. |
| `5` | `u32` | `targetSerial` | Optional focus/taunt target serial (`0` if none). |
| `9` | `u8` | `roleState` | `0xFF = Locked (< Lvl 10)`, else `PetCombatRole` enum byte. **Ignored on `C -> S`**; server-authoritative on `S -> C`. |

- Server `C -> S` handler enforces `pet != null && !pet.Deleted && pet.ControlMaster == from`, control range check, valid `directive <= 4`, and ignores client-supplied `roleState`.
- Server `S -> C` pushes via post-`Welcome` `RegisterNegotiatedHandler(Cap_PetDirective, ...)`, `CreatureEvents.ControlMasterChangedEvent`, and level-10 `PetCombatRole` unlock.

#### `0x0A InstanceStatus` (Server -> Client, 16 B payload, `len = 21`, gated by `Cap_InstanceStatus`)
| Offset | Type | Field | Notes |
| :--- | :--- | :--- | :--- |
| `0` | `u16` | `instanceId` | Active dungeon blueprint / slot ID (`0` when `state=0`). |
| `2` | `u8` | `state` | `0=None/Exit`, `1=Active`, `2=Completed`, `3=Failed`, `4=Evacuating`. |
| `3` | `u8` | `scalingTier` | Party/solo scaling tier (`1..N`). |
| `4` | `u8` | `difficultyScalar` | Percentage scalar (e.g., `100` = 1.00×, `150` = 1.50×). |
| `5` | `u32` | `elapsedMs` | Milliseconds elapsed since instance start. |
| `9` | `u32` | `remainingMs` | Milliseconds remaining before timeout (`0` if untimed). |
| `13` | `u16` | `objectivesMask` | Bitmask of completed encounter objectives (`bits 0..15`). |
| `15` | `u8` | `bossPhase` | Active boss phase index (`0` = pre-boss, `1..N` = boss phases). |

---

### 3.4 Locked `0x06 StructuredItemTooltip` Enum Tables (C# <-> C++ 1:1 Parity)

Aligned directly with CrossUO `EquipmentCompare.h` (`ParsedEquipmentStats`, `EquipCategory`), `PaperdollSlots_rules.h` (`OL_*` incl. extended jewelry), and ModernUO `AOS.cs` / `Layer.cs` / `SkillName`:

#### 3.4.1 `TooltipSlotKind` (`u8`)
| Value | Name | ModernUO `Layer` / CrossUO `OL_*` Mapping | `EquipCategory` |
| :--- | :--- | :--- | :--- |
| `0` | `None` | Non-equipment / unknown | `Unknown` |
| `1` | `OneHandedWeapon` | `Layer.OneHanded` (`OL_1_HAND`) weapon | `Weapon` |
| `2` | `TwoHandedWeapon` | `Layer.TwoHanded` (`OL_2_HAND`) weapon | `Weapon` |
| `3` | `Shield` | `Layer.TwoHanded` (`OL_2_HAND`) shield | `ArmorOrShield` |
| `4` | `Helmet` | `Layer.Helm` (`OL_HELMET`) | `ArmorOrShield` |
| `5` | `Neck` | `Layer.Neck` (`OL_NECKLACE`) | `ArmorOrShield` |
| `6` | `Arms` | `Layer.Arms` (`OL_ARMS`) | `ArmorOrShield` |
| `7` | `Gloves` | `Layer.Gloves` (`OL_GLOVES`) | `ArmorOrShield` |
| `8` | `Chest` | `Layer.InnerTorso`, `MiddleTorso`, `Shirt` (`OL_TORSO`, `OL_TUNIC`, `OL_SHIRT`) | `ArmorOrShield` |
| `9` | `Legs` | `Layer.Pants`, `InnerLegs`, `OuterLegs` (`OL_PANTS`, `OL_LEGS`, `OL_SKIRT`) | `ArmorOrShield` |
| `10` | `Shoes` | `Layer.Shoes` (`OL_SHOES`) | `ArmorOrShield` |
| `11` | `CloakOrQuiver` | `Layer.Cloak` (`OL_CLOAK`) | `ArmorOrShield` |
| `12` | `Waist` | `Layer.Waist` (`OL_WAIST`) | `ArmorOrShield` |
| `13` | `Talisman` | `Layer.Talisman` (`OL_TALISMAN`) | `JewelryOrUtility` |
| `14` | `Ring` | `Layer.Ring` (`OL_RING`..`OL_RING_6`) | `JewelryOrUtility` |
| `15` | `Bracelet` | `Layer.Bracelet` (`OL_BRACELET`..`OL_BRACELET_2`) | `JewelryOrUtility` |
| `16` | `Earrings` | `Layer.Earrings` (`OL_EARRINGS`..`OL_EARRINGS_2`) | `JewelryOrUtility` |
| `17` | `Utility` | Spellbook / Instrument / Tool / Container | `JewelryOrUtility` |
| `18` | `Robe` | `Layer.OuterTorso` (`OL_ROBE`, matching `EquipmentCompare.cpp` `"Robe"` slot separation) | `ArmorOrShield` |
| `19..255` | *Reserved* | Future slot kinds (client falls back to `Unknown`) | `Unknown` |

> **Comparison-Key Invariant:** Equipped-item slot comparison (`BuildEquipmentComparison` in `EquipmentCompare.{h,cpp}` and `PaperdollSlots_rules.h`) remains strictly keyed on the item's exact UO `Layer` (`OL_*`, including extended jewelry `OL_RING_2..6`, `OL_EARRINGS_2`, `OL_BRACELET_2`, `OL_ROBE`, `OL_SHIRT`, and `OL_SKIRT`), while `TooltipSlotKind` drives dark-gothic card slot badges and `EquipCategory` fallback classification.

#### 3.4.2 `TooltipRarity` (`u8`)
| Value | Name | Classification Rule |
| :--- | :--- | :--- |
| `0` | `Common` | Standard non-magical item |
| `1` | `Uncommon` | Exceptional or minor magical item (1–2 affixes) |
| `2` | `Rare` | Major magical item (3–4 affixes) |
| `3` | `Epic` | High-end magical (5+ affixes) or minor artifact (`ArtifactRarity` `1..9`) |
| `4` | `Legendary` | Major artifact (`ArtifactRarity >= 10`) |
| `5` | `Mythic` | Unique / Relic / Excelsior endgame tier |
| `6..255` | *Reserved* | Client clamps to highest known border style |

#### 3.4.3 `TooltipStatId` (`u16`)
Every stat entry transmits `(u16 statId, i32 value, i32 maxValue)`. Unknown `statId` entries MUST be skipped cleanly by clients.

| Range / ID | Constant Name | `value` Semantics | `maxValue` Semantics | CrossUO / ModernUO Alignment |
| :--- | :--- | :--- | :--- | :--- |
| **Weapon Core (`0x0001..0x001F`)** | | | | |
| `0x0001` | `WeaponDamageRange` | `MinDamage` | `MaxDamage` | `BaseWeapon.MinDamage` / `MaxDamage` |
| `0x0002` | `WeaponSpeedMs` | Base swing time in ms (`MLSpeed * 1000`, or legacy speed × 1000 when `maxValue == 1`) | `0 = MLSeconds`, `1 = LegacySpeed` | `ParsedEquipmentStats::WeaponSpeed` / `SpeedIsMlSeconds` |
| `0x0003` | `WeaponHandedness` | `1 = OneHanded`, `2 = TwoHanded` | `0` | `IsOneHanded` / `IsTwoHanded` |
| `0x0004` | `WeaponMaxRange` | Tiles | `0` | `MaxRange` |
| `0x0005` | `WeaponMinThrowRange` | Tiles | `0` | `MinThrowRange` |
| `0x0006` | `WeaponSkill` | `(int)SkillName` | `0` | `BaseWeapon.Skill` / `WeaponSkillCliloc` |
| `0x0007` | `PhysDamagePct` | `0..100` (%) | `0` | `AosElementAttribute.Physical` |
| `0x0008` | `FireDamagePct` | `0..100` (%) | `0` | `AosElementAttribute.Fire` |
| `0x0009` | `ColdDamagePct` | `0..100` (%) | `0` | `AosElementAttribute.Cold` |
| `0x000A` | `PoisonDamagePct` | `0..100` (%) | `0` | `AosElementAttribute.Poison` |
| `0x000B` | `EnergyDamagePct` | `0..100` (%) | `0` | `AosElementAttribute.Energy` |
| `0x000C` | `ChaosDamagePct` | `0..100` (%) | `0` | `AosElementAttribute.Chaos` |
| `0x000D` | `DirectDamagePct` | `0..100` (%) | `0` | `AosElementAttribute.Direct` |
| `0x000E` | `WeaponBalanced` | `1 = true` | `0` | `ParsedEquipmentStats::Balanced` |
| `0x000F` | `WeaponVelocity` | Velocity % | `0` | `ParsedEquipmentStats::Velocity` |
| `0x0010` | `PoisonCharges` | Current charges | Max charges (`0` if unknown) | `ParsedEquipmentStats::PoisonCharges` |
| **Shared `AosAttribute` (`0x0020..0x003F`)** | | | | |
| `0x0020` | `RegenHits` | Points | `0` | `AosAttribute.RegenHits` |
| `0x0021` | `RegenStam` | Points | `0` | `AosAttribute.RegenStam` |
| `0x0022` | `RegenMana` | Points | `0` | `AosAttribute.RegenMana` |
| `0x0023` | `DefendChance` | % (DCI) | `0` | `AosAttribute.DefendChance` |
| `0x0024` | `AttackChance` | % (HCI) | `0` | `AosAttribute.AttackChance` |
| `0x0025` | `BonusStr` | Points | `0` | `AosAttribute.BonusStr` |
| `0x0026` | `BonusDex` | Points | `0` | `AosAttribute.BonusDex` |
| `0x0027` | `BonusInt` | Points | `0` | `AosAttribute.BonusInt` |
| `0x0028` | `BonusHits` | Points | `0` | `AosAttribute.BonusHits` |
| `0x0029` | `BonusStam` | Points | `0` | `AosAttribute.BonusStam` |
| `0x002A` | `BonusMana` | Points | `0` | `AosAttribute.BonusMana` |
| `0x002B` | `WeaponDamage` | % (DI) | `0` | `AosAttribute.WeaponDamage` |
| `0x002C` | `WeaponSpeed` | % (SSI) | `0` | `AosAttribute.WeaponSpeed` |
| `0x002D` | `SpellDamage` | % (SDI) | `0` | `AosAttribute.SpellDamage` |
| `0x002E` | `CastRecovery` | Points (FCR) | `0` | `AosAttribute.CastRecovery` |
| `0x002F` | `CastSpeed` | Points (FC) | `0` | `AosAttribute.CastSpeed` |
| `0x0030` | `LowerManaCost` | % (LMC) | `0` | `AosAttribute.LowerManaCost` |
| `0x0031` | `LowerRegCost` | % (LRC) | `0` | `AosAttribute.LowerRegCost` |
| `0x0032` | `ReflectPhysical` | % | `0` | `AosAttribute.ReflectPhysical` |
| `0x0033` | `EnhancePotions` | % | `0` | `AosAttribute.EnhancePotions` |
| `0x0034` | `Luck` | Points | `0` | `AosAttribute.Luck` |
| `0x0035` | `SpellChanneling` | `1 = true` | `0` | `AosAttribute.SpellChanneling` |
| `0x0036` | `NightSight` | `1 = true` | `0` | `AosAttribute.NightSight` |
| `0x0037` | `IncreasedKarmaLoss` | % (lower is better) | `0` | `AosAttribute.IncreasedKarmaLoss` |
| **Weapon & Armor Attributes (`0x0040..0x005F`)** | | | | |
| `0x0040` | `LowerStatReq` | % | `0` | `AosWeaponAttribute` / `AosArmorAttribute.LowerStatReq` |
| `0x0041` | `SelfRepair` | Points | `0` | `AosWeaponAttribute` / `AosArmorAttribute.SelfRepair` |
| `0x0042` | `HitLeechHits` | % | `0` | `AosWeaponAttribute.HitLeechHits` |
| `0x0043` | `HitLeechStam` | % | `0` | `AosWeaponAttribute.HitLeechStam` |
| `0x0044` | `HitLeechMana` | % | `0` | `AosWeaponAttribute.HitLeechMana` |
| `0x0045` | `HitLowerAttack` | % | `0` | `AosWeaponAttribute.HitLowerAttack` |
| `0x0046` | `HitLowerDefend` | % | `0` | `AosWeaponAttribute.HitLowerDefend` |
| `0x0047` | `HitMagicArrow` | % | `0` | `AosWeaponAttribute.HitMagicArrow` |
| `0x0048` | `HitHarm` | % | `0` | `AosWeaponAttribute.HitHarm` |
| `0x0049` | `HitFireball` | % | `0` | `AosWeaponAttribute.HitFireball` |
| `0x004A` | `HitLightning` | % | `0` | `AosWeaponAttribute.HitLightning` |
| `0x004B` | `HitDispel` | % | `0` | `AosWeaponAttribute.HitDispel` |
| `0x004C` | `HitColdArea` | % | `0` | `AosWeaponAttribute.HitColdArea` |
| `0x004D` | `HitFireArea` | % | `0` | `AosWeaponAttribute.HitFireArea` |
| `0x004E` | `HitPoisonArea` | % | `0` | `AosWeaponAttribute.HitPoisonArea` |
| `0x004F` | `HitEnergyArea` | % | `0` | `AosWeaponAttribute.HitEnergyArea` |
| `0x0050` | `HitPhysicalArea` | % | `0` | `AosWeaponAttribute.HitPhysicalArea` |
| `0x0051` | `UseBestSkill` | `1 = true` | `0` | `AosWeaponAttribute.UseBestSkill` |
| `0x0052` | `MageWeapon` | Skill penalty `0..29` (lower is better) | `0` | `AosWeaponAttribute.MageWeapon` / `MageWeaponPenalty` |
| `0x0053` | `DurabilityBonus` | % | `0` | `AosWeaponAttribute` / `AosArmorAttribute.DurabilityBonus` |
| `0x0054` | `MageArmor` | `1 = true` | `0` | `AosArmorAttribute.MageArmor` |
| **Elemental Resists (`0x0060..0x006F`)** | | | | |
| `0x0060` | `PhysicalResist` | Total % | `0` | `BaseArmor`/`BaseWeapon` Physical Resist |
| `0x0061` | `FireResist` | Total % | `0` | Fire Resist |
| `0x0062` | `ColdResist` | Total % | `0` | Cold Resist |
| `0x0063` | `PoisonResist` | Total % | `0` | Poison Resist |
| `0x0064` | `EnergyResist` | Total % | `0` | Energy Resist |
| **Durability, Metadata, Slayers, Excelsior & Traits (`0x0070..0x008F`)** | | | | |
| `0x0070` | `Durability` | Current `HitPoints` | `MaxHitPoints` | `DurabilityCur` / `DurabilityMax` |
| `0x0071` | `StrengthReq` | Required STR | `0` | `StrengthReq` |
| `0x0072` | `ArtifactRarity` | Rarity tier int | `0` | `ArtifactRarity` |
| `0x0073` | `QuiverDamageMod` | % | `0` | `QuiverDamageMod` |
| `0x0074` | `TalismanKiller` | Bonus % | Slayer/creature cliloc ID | `TalismanKiller` |
| `0x0075` | `TalismanProtection` | Protection % | Slayer/creature cliloc ID | `TalismanProtection` |
| `0x0076` | `TalismanExceptional` | Bonus % | `0` | `TalismanExceptional` |
| `0x0077` | `TalismanSuccess` | Bonus % | `0` | `TalismanSuccess` |
| `0x0078` | `Slayer` | Slayer cliloc ID | `0` | Repeatable per slayer on item (`SlayerClilocs`) |
| `0x0079` | `WeaponLevel` | Current weapon level | Max weapon level | Excelsior Weapon Leveling |
| `0x007A` | `MaterialGrade` | `(int)CraftResource` | `0` | `ExcelsiorMaterials` / `MaterialGrade` |
| `0x007B` | `TraitSockets` | Filled sockets | Max sockets | Forward-compat for `MOD-035` `TraitStore` |
| `0x007C` | `TraitRelicTier` | Relic tier / rank | `0` | Forward-compat for `MOD-035` `TraitStore` |
| **Skill Bonuses (`0x0100..0x01FF`)** | | | | |
| `0x0100 + (u16)SkillName` | `SkillBonus(SkillName)` | Bonus in **tenths** (`+10.5` = `105`) | `0` | `AosSkillBonuses` / `EquipmentSkillBonus` |
| `0x0200..0xFFFF` | *Reserved* | Future minor extensions | — | Unknown IDs ignored safely |

---

## 4. Security, Lifecycle, Abuse Controls & Ratified Hardening Amendments

1. **Zero Unsolicited Frames:** `ModernProtocolRouter.TryGetCaps(NetState, out ModernClientCaps)` MUST return `true` and `caps.HasCap(bit)` MUST match before any `0xF0 0xB0` packet is written. Stock clients receive **0 bytes/sec** of `0xF0 0xB0`.
2. **Weak-Reference State, Disconnect & Relog Cleanup:** Store negotiated state in `ConditionalWeakTable<NetState, ModernClientCaps>` (zero edits to `Projects/Server/Network/NetState/NetState.cs`). Subscribe `EventSink.BeforeDisconnected` (`Action<Mobile>`, checking `if (m.NetState is { } ns)`) to remove entries proactively before socket disposal, AND clear/replace any stale capability entry on character-select / re-login transitions so no session state carries across characters on the same socket. On CrossUO, `ConnectionManager.cpp` clears negotiated `ModernProtocol` caps on disconnect/socket drop.
3. **Deterministic Version Downgrade & Live Server-Initiated Revocation (`Revoke-Only 0x02 Welcome` — Ratified Amendment):**
   - On `0x01 Hello`, server negotiates `negotiatedProtoVer = (clientProtoVer == 0) ? 0 : Math.Min(clientProtoVer, ServerMaxProtoVer)` (currently `1`); if `negotiatedProtoVer == 0`, client disables modern extensions and stays on stock fallbacks.
   - To make live rollback (`modernProtocol.enabled=false` or disabling individual capability bits mid-session) effective for **already-connected** sessions without requiring reconnect, the server MAY send an unsolicited **revoke-only `0x02 Welcome`** (strictly shrinking `enabledCapFlags`, including `0` to disable all extensions) to any already-negotiated `NetState`. On receipt, CrossUO MUST update its active capability mask, clear affected extension UI/timers/telegraphs, and resume stock fallbacks cleanly **without** re-firing `RegisterNegotiatedHandler` or losing authoritative items/tabs/gameplay state.
4. **Asymmetric Payload Caps & Global Inbound Rate / Violation Guard (Ratified Amendment):**
   - Hard-reject inbound payloads `> 512 B` (and `< 5 B` total length or trailing/truncated bytes relative to opcode schema) before opcode parsing; assert outbound payloads `<= 4096 B`.
   - Enforce a **global per-`NetState` inbound frame-rate and malformed-frame violation guard** across **all** `0xF0 0xB0` opcodes (covering unknown opcodes, server-only opcodes sent `C -> S`, malformed lengths, and aggregate flood bursts — dropping offending frames, logging throttled warnings via `LogFactory`, and rate-throttling/disconnecting sustained abusers), in addition to per-opcode token-bucket limits (using wraparound-safe `Core.TickCount`):
     - `0x01 Hello`: Single-handshake idempotent (1 accepted per session; duplicates ignored/throttled).
     - `0x06 StructuredItemTooltip Request`: `<= 10/s` (burst `10`).
     - `0x07 StashTabSync` (`0x01`, `0x03`, `0x04`, `0x05`): `<= 4/s` (burst `4`).
     - `0x09 PetDirective`: `<= 6/s` (burst `6`).
5. **Server-Side Authorization & Signedness Hygiene:**
   - `0x06`: Verify `item != null && !item.Deleted && from.CanSee(item)` plus parent-container privacy, ownership, and reachability checks.
   - `0x07`: Revalidate `from.BankBox?.Opened == true`, `BankBox` capacity before `CreateTab`, empty bag before `DeleteTab`, idempotency against duplicate retries, UTF-8 validity & `nameLen <= 32`; emit player message + fresh `0x02 Snapshot` on rejection.
   - `0x09`: Verify `pet != null && !pet.Deleted && pet.ControlMaster == from`, valid `directive <= 4`, and control range; ignore client `roleState`.
   - Clamp spatial `i16 worldX/worldY` and guard `u32` ms durations against overflow/wraparound in both codecs.
6. **`0x06 StructuredItemTooltip` Priority Truncation & Stock `0xD6` OPL Coexistence (Ratified Amendment):**
   - `0x06` **supplements** (never replaces) stock `0xD6` OPL for item names, crafter marks, and non-numeric flavor lines.
   - If an item carries more than `64` structured stats, the server applies deterministic priority truncation (weapon core -> resists -> core AOS combat attributes -> weapon/armor hit mods -> durability/metadata/traits -> skill bonuses) and the client retains full stock `0xD6` OPL fallback text for any remaining lines.
7. **Shared Cross-Fork Golden Byte Test Vectors & Phased Opcode Lock (Ratified Amendment):**
   - Envelope framing (`[0xF0][u16 len][0xB0][u8 op][payload]`), `0x01 Hello`, and `0x02 Welcome` (including revoke-only `0x02`) are frozen immediately for Wave 0B, verified by **identical shared golden byte vectors** in both `MOD-005` (`ModernProtocolRouterTests.cs`) and `MOD-006` (`modern_protocol_test.cpp`).
   - Each subsequent opcode (`0x03`–`0x0A`, plus `0x06` enum constants) MUST add matching C# and C++ golden byte test vectors when its Phase 3/5 slice lands so C# and C++14 codecs cannot silently drift.
8. **Zero Hot-Path GC Allocations:** Server serializers write directly to `SpanWriter` / `NetState.Writer` (or `STArrayPool<byte>.Shared`), obeying `ModernUO/CLAUDE.md` #4/#5 and staying `<= 8 KB/s` per active combat client.

---

## 5. Rollback Plan & Reversibility

- **Live Server Kill-Switch:** Setting `modernProtocol.enabled=false` (or clearing individual capability bits in `serverEnabledCapFlags`) immediately disables future `0x02 Welcome` grants **and** broadcasts a revoke-only `0x02 Welcome` (`enabledCapFlags = 0` or reduced mask) to all already-negotiated sessions so active clients clear extension UI and revert seamlessly to stock packets (`0x0B`, `0xC8`, `0xD6`, `0xDF`, particle telegraphs, nested `BankBox` bags, pet speech/context menus) without disconnecting.
- **Client Isolation:** CrossUO's `ModernProtocol.{h,cpp}` is a pure zero-dependency framing module with multi-subscriber `std::vector<HandlerFn>` dispatch; connecting to a stock server (no `0x02 Welcome`) keeps all features on their stock/local fallbacks with zero protocol errors.

---

## 6. Advisory Board Verdicts

> **Status:** `Completed — 3/3 Delphi Consensus on Option A + Owner Ratified (2026-11-26)`  
> **Run ID:** `2026-11-26-1823-adr-002-brief` · **Execution Mode:** `tier-1-copilot-sdk-bridge` · **Mode:** `delphi` · **Rounds:** `2`

| Seat | Model / Effort | Recommendation | Confidence (1–10) | Primary Risk Named | Run ID |
| :--- | :--- | :--- | :---: | :--- | :--- |
| `advisor-1-anthropic` (`fable`) | `claude-fable-5.2` (`xhigh`) | **Option A** (freeze framing + `Hello`/`Welcome` now; lock each opcode with tests as it ships) | `8` | Post-ship layout defect hits an untested version-mismatch path. | `2026-11-26-1823-adr-002-brief` |
| `advisor-2-openai` (`openai`) | `gpt-6.2-astra` (`xhigh`) | **Option A** (before freezing v1: add live capability revocation, aggregate traffic/rate budget, and byte-exact shared contract) | `8` | Live rollback fails for already-connected sessions unless server can revoke active capabilities mid-session. | `2026-11-26-1823-adr-002-brief` |
| `advisor-3-google` (`gemini`) | `gemini-4-neon` (`high`) | **Option A** (before freezing v1: add server-initiated capability revocation, global inbound rate/violation guard, `0x06` truncation/OPL fallback rules, and shared golden byte vectors) | `8` | Silent semantic drift across hand-maintained C# and C++14 codecs, locked `0x06` enum tables, and `revisionSeq` invalidation paths. | `2026-11-26-1823-adr-002-brief` |

- **Delphi Round 2 Triggered?:** Yes (3/3 consensus at `8 / 8 / 8` confidence).
- **Synthesis Notes:**
  1. *Consensus:* Unanimous 3/3 on **Option A** across all three verified providers.
  2. *Dissent / Nuances:* Zero option dissent; refinements focused on freeze discipline and four zero-wire-breakage hardenings, all folded into §4–§5: revoke-only `0x02 Welcome`, global inbound rate/violation guard, shared C#/C++ golden byte test vectors, and `0x06` priority truncation + `0xD6` OPL coexistence.
  3. *Unnamed Risk Classes Captured:* Re-login / character-switch session carryover on the same TCP socket; `i16` world-coordinate / `u32` ms wraparound overflow under malformed timestamps.
  4. *Assumptions Closed:* Framing + `Hello`/`Welcome` lock immediately for Wave 0B (`MOD-005`/`MOD-006`) with shared golden byte vectors; per-opcode golden vectors lock as each Phase 3/5 slice lands.
- **Owner Ratification:** **Ratified Option A with all panel hardening amendments (2026-11-26).**

---

## 7. Pre-Wave Interface Lock Gate Checklist

Signed off by Coordinator & Owner (`2026-11-26`) before Wave 0B (`MOD-005`, `MOD-006`) begins:

- [x] `/advisory-board` consultation completed (`2026-11-26-1823-adr-002-brief`, 3/3 Option A) and verdicts + synthesis recorded above.
- [x] Owner explicitly ratified `ADR-002` (including the `0x06` `slotKind` [0..18 w/ `Robe` + UO `Layer` comparison invariant], `rarity`, and `statId` enum tables in §3.4 plus §4 hardening amendments).
- [x] Envelope `[0xF0][u16 len][0xB0][u8 op][payload]` (`len = 5 + payloadBytes`, `clientProtoVer = 1`), all 10 opcodes `0x01`–`0x0A`, and 9-bit `u64` capability bitmask match `BACKLOG.md` §1.1 and `PRD` §5.4 verbatim.
- [x] Asymmetric payload caps (`<= 512 B` in / `<= 4096 B` out), global inbound rate/violation guard + per-opcode rate limits (`0x06 <= 10/s`, `0x07 <= 4/s`, `0x09 <= 6/s`), `ConditionalWeakTable` + `EventSink.BeforeDisconnected`, `RegisterNegotiatedHandler`, and shared golden byte vectors verified against `MOD-005` and `MOD-006` specs.
- [x] Live rollback switch (`modernProtocol.enabled=false` + revoke-only `0x02 Welcome`) and zero unsolicited stock-client frames invariant confirmed.
