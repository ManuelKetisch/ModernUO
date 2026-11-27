# ADR-005: Data-Driven Content Schema, Crafting Integrity & Serialization Coexistence with `[SerializationGenerator]`

- **Status:** `Ratified — Option A (3/3 /advisory-board Consensus + Owner Sign-Off, 2026-11-26)`
- **Program:** Britannia HD-2D 2027 (`PRD-BRITANNIA-HD2D-2027.md`)
- **Phase / Wave / Slice:** Phase 0 · Wave 0A · `MOD-003`
- **Gated Slices:** `MOD-034` (Phase 5 Wave 5A), `MOD-035` (Phase 5 Wave 5B); also provides the non-`sealed` `DataDrivenCreature` base class for `MOD-036` (`TransientInstanceCreature`)
- **Related ADRs:** `ADR-002` (`0x06` forward-compat `TraitSockets`/`TraitRelicTier` stat IDs), `ADR-004` (Conditional Persistence — NOT authored in `MOD-003`; steady-state `World.Snapshot()` p95 measured `11.315 ms <= 15 ms` in `MOD-001`)
- **Ratified Decision:** **Option A — Additive `Distribution/Data/Britannia/*.json` Catalogs (`JsonConfig`) + Two-Stage Bootstrap + `[SerializationGenerator(0)]` `DataDriven*` Archetype Hosts + Dedicated `GenericPersistence` `TraitStore` Side-Table, with Verified Codebase Proofs & Panel Hardening Amendments (§3.6)**

---

## 1. Context & Verified Codebase Seams

Today, crafting recipes (`DefBlacksmithy.cs`, etc.), loot tables (`LootPack.cs`), and encounter creatures/gear in ModernUO are hard-coded in C# (`Projects/UOContent/`). Adding or tuning content requires recompilation and shard restarts, while attaching new ARPG traits (sockets, relic affixes, encounter modifiers) to existing `Item`/`Mobile` classes risks mutating upstream `[SerializationGenerator]` schemas and breaking live world saves.

Direct verification of `ModernUO/` establishes six critical invariants (`PRD-BRITANNIA-HD2D-2027.md` §3(i), §4.3, §5.5 `S4`):

1. **ModernUO Source-Generated Serialization (`ModernUO/dev-docs/serialization.md`, `Projects/Server/Serialization/GenericPersistence.cs`):**
   - New serializable entity classes use `[SerializationGenerator(0)]` with `[SerializableField(index)]`, `[InternString]`, and `[AfterDeserialization]` hooks.
   - `GenericPersistence` (`Projects/Server/Serialization/GenericPersistence.cs`) provides a first-class, atomic, save-directory-scoped side-table file (`<SavePath>/<Name>/<Name>.bin`), serialized on a dedicated background worker chunk via `World.PushSingleToCache(this)` during `World.Snapshot()` and restored atomically alongside entity saves in `Saves.next -> Saves/`.
   - **Critical threading invariant:** `GenericPersistence.Serialize(IGenericWriter writer)` executes on a serialization worker thread during `World.Snapshot()` — it **MUST NEVER** mutate in-memory dictionaries or collections.

2. **Two-Stage Bootstrap & `CraftSystem` Lifecycle (`ModernUO/Projects/UOContent/Engines/Craft/Core/{CraftSystem.cs,CraftItem.cs}`):**
   - `CraftSystem`'s constructor (`CraftSystem.cs:20-35`) calls abstract `InitCraftList()` when each concrete `Def*.cs` singleton initializes during `Initialize()` (which runs *after* `Configure()` and *after* `World.Load()`).
   - Meanwhile, `World.Load()` deserializes persisted `DataDrivenWeapon` / `DataDrivenArmor` / `DataDrivenCreature` entities and invokes `[AfterDeserialization]` *before* `Initialize()` runs.
   - Therefore, catalog JSON loading MUST occur in **`Configure()`** (Stage 1, so `[AfterDeserialization]` immediately resolves `_definitionId`), while data-driven recipe injection MUST run inside **`CraftSystem`'s constructor immediately after `InitCraftList()`** (Stage 2) via a static `CraftSystem` registry, plus runtime `[ReloadBritanniaData`.
   - `CraftItem` (`CraftItem.cs:147-162`) already has a 4-arg constructor `CraftItem(Type type, TextDefinition groupName, TextDefinition name, int itemId)` with `_itemId` — extending `CraftItem` with optional `DataDrivenDefinitionId` and `Func<Item>` factory cleanly reuses `_itemId` without breaking existing `AddCraft` overloads.

3. **`Enhance.cs` & `Resmelt.cs` Multi-Recipe Ingot-Duplication Exploit Seam (`Enhance.cs:61`, `Resmelt.cs:63`):**
   - Both `Enhance.Invoke()` (`Enhance.cs:61`) and `Resmelt.InternalTarget.Resmelt()` (`Resmelt.cs:63`) currently look up the recipe solely by CLR type:
     ```csharp
     var craftItem = craftSystem.CraftItems.SearchFor(item.GetType());
     ```
   - When multiple JSON recipes share a single CLR host class (`typeof(DataDrivenWeapon)` or `typeof(DataDrivenArmor)`), `SearchFor(typeof(DataDrivenWeapon))` always returns the **first** recipe registered for that CLR type! If Recipe A costs 20 ingots and Recipe B costs 4 ingots, crafting Recipe B and resmelting it would match Recipe A and yield `20 / 2 = 10` ingots — an **infinite ingot duplication exploit** (and wrong skill/resource checks in `Enhance.cs`).
   - Both `Enhance.cs` and `Resmelt.cs` MUST therefore match `item` by **`DataDrivenDefinitionId` first** before falling back to `SearchFor(item.GetType())`.

4. **Non-`sealed` `DataDrivenCreature` Inheritance Seam (`BaseCreature.cs:150, 872, 932`):**
   - `BaseCreature` is `public abstract partial class BaseCreature : Mobile, IHonorTarget, IQuestGiver` with `(Serial serial) : base(serial)`.
   - Phase 5 `MOD-036` (`TransientInstanceCreature`) subclasses `DataDrivenCreature` with `override bool SkipSerialization => true` so instanced dungeon bosses reuse JSON creature archetypes while never leaking into persisted world saves.
   - Therefore, `DataDrivenCreature` MUST be **`public partial class DataDrivenCreature : BaseCreature`** (explicitly **non-`sealed`**) exposing `public DataDrivenCreature(string definitionId)`; `[SerializationGenerator(0)]` automatically generates `public DataDrivenCreature(Serial serial) : base(serial)` (directly callable by `TransientInstanceCreature` without declaring a conflicting manual `protected` serial constructor).

5. **Serial Reuse & Orphan Cleanup Constraints (`World.FindEntity`, `PlayerMobile.PlayerDeletedEvent`, `CreatureEvents.CreatureDeletedEvent`):**
   - ModernUO has **no global `Item` delete event** and **no pre-save pruning hook**; deleted entity `Serial`s can be recycled by `GenericEntityPersistence.NewEntity`.
   - Storing traits solely keyed by `Serial` without a generation guard risks silently attaching stale traits from a deleted item/mobile to a newly allocated entity with the same `Serial`.

6. **Strict `[UOContent-only]` Engine Boundary:**
   - All of `MOD-034` and `MOD-035` must reside exclusively under `ModernUO/Projects/UOContent/` and `ModernUO/Distribution/Data/Britannia/` with **zero edits to `Projects/Server/`** and zero schema bumps on existing `BaseWeapon`/`BaseArmor`/`BaseCreature`.

---

## 2. Options Evaluated

### Option A — Additive JSON Catalogs (`JsonConfig`) + `[SerializationGenerator(0)]` `DataDriven*` Hosts + Dedicated `GenericPersistence` `TraitStore` Side-Table *(Recommended)*
- **Mechanism:** Author additive JSON files under `ModernUO/Distribution/Data/Britannia/{recipes,loot,archetypes}/*.json` parsed via built-in `Server.Json.JsonConfig.Deserialize<T>()` in `Configure()`; host data-driven items/creatures via three lightweight `[SerializationGenerator(0)]` subclasses (`DataDrivenWeapon`, `DataDrivenArmor`, non-`sealed` `DataDrivenCreature`) storing `[InternString] _definitionId` + sparse roll overrides; persist modular traits on *any* existing `Item`/`Mobile` in a dedicated `[UOContent-only]` `GenericPersistence` `TraitStore` guarded by `(AssemblyHandler.GetTypeHash(entity.GetType()), entity.Created.Ticks)`.
- **Advantages:**
  - **Zero core schema churn:** Existing `BaseWeapon`, `BaseArmor`, `BaseCreature`, and all live world saves load untouched with zero version bumps or upstream merge conflicts.
  - **100% atomic save/backup compatibility:** `TraitStore` (`<SavePath>/BritanniaTraits/BritanniaTraits.bin`) participates natively in ModernUO's `World.Snapshot()` and atomic `Saves.next -> Saves/` swap.
  - **Zero external dependencies:** Uses ModernUO's existing `Server.Json.JsonConfig` and `GenericPersistence` infrastructure, strictly `[UOContent-only]`.
  - **Safe hot-reload & clean degradation:** Unknown `_definitionId` degrades safely (never throws or deletes player gear); `[ReloadBritanniaData` refreshes recipes/loot/archetypes on-loop without restart.
- **Drawbacks:**
  - Requires explicit `DataDrivenDefinitionId` lookup before `SearchFor(item.GetType())` in `Enhance.cs` and `Resmelt.cs` (and `CraftGump`/`CraftContext` cleanup on reload).
  - Side-table `TraitStore` requires active orphan management (mobile delete events + bounded main-loop timer sweep + read-only `Serialize` filter + `PostDeserialize` prune) and generation-guard verification on every read/write.
  - `[AfterDeserialization]` rehydration means mutating a JSON archetype definition updates base stats of existing instances on reload unless snapshotted into sparse roll overrides (must be documented explicitly as intentional vs. snapshotted fields).

### Option B — Bumping Core `[SerializationGenerator]` Versions on `BaseWeapon`, `BaseArmor`, `BaseCreature`, and `Item`/`Mobile`
- **Mechanism:** Add `_definitionId` and embedded `TraitBag` fields directly onto core entity classes (`Item.cs`, `Mobile.cs`, `BaseWeapon.cs`, `BaseArmor.cs`, `BaseCreature.cs`), bumping serialization versions and migrating `.vN.json` descriptors.
- **Advantages:**
  - Direct O(1) field access on every entity with zero side-table lookup or orphan-cleanup lifecycle; traits die automatically with their owning entity.
- **Drawbacks:**
  - **Severe upstream merge friction & `Projects/Server/` boundary breach:** `Item.cs` and `Mobile.cs` live in `Projects/Server/` and use manual `Serialize`/`Deserialize` (not `[SerializationGenerator]`), requiring engine-approval patches and permanent divergence from upstream ModernUO save formats.
  - **Irreversible save lock-in:** Once a live shard saves with bumped core entity versions, rolling back the modernization branch renders the save unloadable without a custom migration tool.
  - Bloats memory across all `~100,000–500,000` world entities even though `< 5%` carry modular traits.

### Option C — External SQLite Content & Trait Database
- **Mechanism:** Store recipes, loot tables, archetypes, and per-entity traits in an external SQLite database file beside `Distribution/`.
- **Advantages:**
  - Relational querying, indexing, and atomic SQL transactions for traits and catalogs.
- **Drawbacks:**
  - **Breaks ModernUO's single-directory atomic `Saves.next -> Saves/` consistency:** Rolling back or restoring a `Saves/` snapshot leaves SQLite out of sync with entity `Serial`s and inventory state (classic split-brain duplication/loss bug).
  - Violates `ModernUO/CLAUDE.md` single-threaded hot-path discipline (disk I/O or WAL locking on the main event loop, or async thread-marshaling complexity) and adds native `libsqlite3` packaging/NuGet dependency overhead.
  - Loses human-readable Git-diffable JSON authoring for recipes/loot/archetypes.

---

## 3. Architectural Specification & Locked Contracts (Under Option A)

### 3.1 Directory Layout & Schema Versioning (`MOD-034`)
All catalogs live under `ModernUO/Distribution/Data/Britannia/` and are strictly **additive** (existing hard-coded C# recipes, loot, and creatures remain untouched):
- `ModernUO/Distribution/Data/Britannia/recipes/*.json`
- `ModernUO/Distribution/Data/Britannia/loot/*.json`
- `ModernUO/Distribution/Data/Britannia/archetypes/*.json`

Every JSON file MUST include top-level `"schemaVersion": 1` and validate cleanly via `Server.Json.JsonConfig.Deserialize<T>()`. Invalid files log structured errors via `LogFactory` and are rejected atomically (preserving the previous valid catalog on `[ReloadBritanniaData`).

- **Recipe Definition (`RecipeDef`):** `id` (unique string), `craftSystem` (`Blacksmithy`, `Tailoring`, `Carpentry`, `Tinkering`, `Alchemy`, `Inscription`, `BowFletching`, `Cooking`), `group`, `name`, `itemId` (numeric graphic ID passed to `CraftItem`'s existing `itemId` ctor), `hostKind` (`Weapon` | `Armor` | `ClrType`), `definitionId` (target archetype ID when hostKind is `Weapon`/`Armor`), `minSkill`, `maxSkill`, `resources[]` (`type`, `name`, `amount`), `optionalFlags` (`useAllRes`, `needHeat`, `needOven`, `forceNonExceptional`, `canEnhance`, `canResmelt`).
- **Loot Table Definition (`LootTableDef`):** `id`, `rollsMin`, `rollsMax`, `entries[]` (`weight`, `dropChance`, `kind`: `Archetype` | `ClrType` | `Gold`, `definitionId` / `typeName`, `minAmount`, `maxAmount`, `scalingTierMin`), `attachToCreatures[]` (additive hook into `LootPack` / `BaseCreature`).
- **Archetype Definition (`ArchetypeDef`):** `id`, `kind` (`Weapon` | `Armor` | `Creature`), `name`, `itemId` / `bodyId`, `hue`, `baseStats` (damage/speed/resists/durability for gear; hits/str/dex/int/resists/ai/fightMode/virtualArmor/lootTableId for creatures), `affixPools[]` (rolled at spawn/craft into persisted sparse overrides so later JSON tweaks do not unexpectedly mutate players' earned rolls).

### 3.2 Two-Stage Bootstrap & Safe Hot-Reload (`MOD-034`)
1. **Stage 1 — `Configure()` (`BritanniaDataCatalog.Configure()`):**
   - Load and validate all `Distribution/Data/Britannia/{recipes,loot,archetypes}/*.json` into immutable read-only lookup dictionaries (`FrozenDictionary` / `Dictionary` swapped on main loop).
   - Runs **before** `World.Load()`, guaranteeing `[AfterDeserialization]` on `DataDrivenWeapon`/`DataDrivenArmor`/`DataDrivenCreature` resolves `_definitionId` cleanly on boot.
2. **Stage 2 — `CraftSystem` Constructor Injection:**
   - At the end of `CraftSystem(int minCraftEffect, int maxCraftEffect, double delay)` immediately after `InitCraftList()` (when each `Def*.cs` singleton initializes during `Initialize()`), register the `CraftSystem` instance in a static registry and invoke `ApplyDataDrivenRecipes()`.
3. **`[ReloadBritanniaData` Command (`AccessLevel.Administrator`, main-loop only):**
   - Parse and validate all JSON catalogs into a staging snapshot first; abort with zero state mutation if any file fails validation.
   - Close all open `CraftGump` and `CraftGumpItem` gumps on online players and reset affected `CraftContext` references so no stale `CraftItem` indices survive reload.
   - Call `ClearDataDrivenRecipes()` + `ApplyDataDrivenRecipes()` across all registered `CraftSystem` instances (idempotent across repeated reloads).

### 3.3 `CraftItem`, `Enhance.cs` & `Resmelt.cs` Exploit-Prevention Contract (`MOD-034`)
- Extend `CraftItem` with:
  - `public string DataDrivenDefinitionId { get; set; }`
  - `public Func<Item> CustomFactory { get; set; }` (used instead of `ItemType.CreateInstance<Item>()` when non-null)
  - Reuse existing `CraftItem(Type type, TextDefinition groupName, TextDefinition name, int itemId)` constructor so `CraftGump` displays the exact archetype graphic without instantiating a throwaway dummy object.
- Add `public static CraftItem SearchForItem(this List<CraftItem> items, Item item)` (or helper on `CraftSystem`) that:
  1. If `item is IDataDrivenItem ddi && !string.IsNullOrEmpty(ddi.DefinitionId)`, searches strictly for `craftItem.DataDrivenDefinitionId == ddi.DefinitionId` (returning `null` — **never** falling back to a different `DataDrivenWeapon` recipe!).
  2. Otherwise, falls back to existing `CraftItems.SearchFor(item.GetType())`.
- **Mandatory Integration:** Call `SearchForItem(item)` in **both** `Engines/Craft/Core/Enhance.cs` (`Invoke`) and `Engines/Craft/Core/Resmelt.cs` (`InternalTarget.Resmelt`), eliminating multi-recipe ingot duplication and wrong-skill enhancement exploits.

### 3.4 `[SerializationGenerator(0)]` Archetype Host Classes (`MOD-034`)
Define interface `IDataDrivenItem { string DefinitionId { get; } }` and three host classes:
- `[SerializationGenerator(0)] public partial class DataDrivenWeapon : BaseWeapon, IDataDrivenItem`
- `[SerializationGenerator(0)] public partial class DataDrivenArmor : BaseArmor, IDataDrivenItem`
- `[SerializationGenerator(0)] public partial class DataDrivenCreature : BaseCreature` — **MUST NOT be `sealed`**; MUST expose:
  - `public DataDrivenCreature(string definitionId)`
  - Auto-generated `public DataDrivenCreature(Serial serial) : base(serial)` from `[SerializationGenerator(0)]` *(do NOT hand-write a conflicting `protected` serial constructor; `MOD-036`'s `TransientInstanceCreature : DataDrivenCreature` chains cleanly to the generated `(Serial)` constructor while overriding `public override bool SkipSerialization => true`)*
- Persisted fields: `[SerializableField(0)] [InternString] private string _definitionId;` + sparse rolled instance overrides (explicitly distinguishing immutable catalog base defaults from persisted per-instance rolls).
- **Unknown `_definitionId` Safety:** If a saved `_definitionId` is missing from JSON on load, `[AfterDeserialization]` logs a throttled warning via `LogFactory` and retains safe fallback stats/name/graphic — **never throwing an exception or deleting the entity**.

### 3.5 Side-Table `TraitStore` / `TraitBag` Lifecycle & Generation Guard (`MOD-035`)
- **Storage:** `TraitStore : GenericPersistence` (name `"BritanniaTraits"`, priority `> 10`, strictly `[UOContent-only]`) holding `Dictionary<Serial, TraitEntry>` on the main event loop.
- **Generation Guard Against Serial Reuse (`GenericEntityPersistence.NewEntity`):**
  Every `TraitEntry` persists:
  ```csharp
  public struct TraitEntry
  {
      public ulong TypeHash;      // AssemblyHandler.GetTypeHash(entity.GetType())
      public long CreatedTicks;   // entity.Created.Ticks
      public TraitBag Bag;        // sockets, relic affixes, encounter tags
  }
  ```
  On every `TryGet(IEntity entity, ...)` / `GetOrCreate(IEntity entity)` / `PostDeserialize`:
  - Verify `entry.TypeHash == AssemblyHandler.GetTypeHash(entity.GetType()) && entry.CreatedTicks == entity.Created.Ticks`.
  - On mismatch (recycled serial), treat as absent and purge/replace the stale entry immediately on the main loop.
- **4-Layer Orphan Pruning (Zero Worker-Thread Mutation):**
  1. **Immediate Mobile Cleanup:** Subscribe `[OnEvent(nameof(PlayerMobile.PlayerDeletedEvent))]` and `[OnEvent(nameof(CreatureEvents.CreatureDeletedEvent))]` to remove deleted mobile entries immediately on-loop.
  2. **Bounded Main-Loop Periodic Timer Sweep:** A low-frequency main-loop `Timer` checks a bounded slice (e.g., `<= 256` entries per tick, `<= 0.1 ms` on-loop) via `World.FindEntity(serial)` and removes dead/mismatched item entries.
  3. **Read-Only Background `Serialize(IGenericWriter)` Filter:** During `World.Snapshot()`, `Serialize(IGenericWriter)` iterates the dictionary **read-only** (zero adds/removes!) and skips writing any entry where `World.FindEntity(serial)` is `null`, `entity.Deleted`, `entity.SkipSerialization` (e.g., `TransientInstanceCreature`), or fails `(TypeHash, CreatedTicks)`.
  4. **`PostDeserialize` Sweep:** After `World.Load()` completes, drop any loaded entry whose entity no longer exists, is `SkipSerialization`, or fails `(TypeHash, CreatedTicks)` (using a versioned `BritanniaTraits.bin` header that distinguishes a missing file on first rollout from a corrupt post-rollout file).

### 3.6 Verified Codebase Proofs & Ratified Panel Hardening Amendments
1. **Verified Codebase Proof — `entity.Created.Ticks` Bit-Exact Persistence:** Directly verified in `Projects/Server/Serialization/GenericEntityPersistence.cs:264,289` (writes `entity.Created.Ticks` into the entity index for **every** `ISerializable` `Item` and `Mobile`) and `:591,646` (restores `entity.Created = created` bit-exact on load). Thus `(AssemblyHandler.GetTypeHash(entity.GetType()), entity.Created.Ticks)` round-trips bit-exact across restarts.
2. **Verified Codebase Proof — `World.Snapshot()` Quiescence:** Directly verified in `Projects/Server/World/World.cs:345-376`: the main game loop freezes for the entire `Persistence.SerializeAll()` window and joins all worker threads (`PauseSerializationThreads()`) **before** transitioning to `WorldState.WritingSave`. Thus `TraitStore.Serialize(IGenericWriter)` reads the exact frozen entity snapshot with zero live-world race (provided it stays strictly read-only and excludes `entity == null || entity.Deleted || entity.SkipSerialization`).
3. **Full Fail-Closed Economic Hook Audit (`MOD-034` Mandatory Gate):** Beyond `Enhance.cs` and `Resmelt.cs`, `MOD-034` MUST grep and audit **all** `CraftItems.SearchFor`, `SearchForSubclass`, and `entity.GetType()` economic/crafting call sites across `Projects/UOContent/` (`Repair`, `CraftContext`, BODs, vendors, quests, salvage, custom Excelsior utilities) so shared `DataDriven*` CLR host types fail closed rather than colliding on type.
4. **Mint-Time Crafting Provenance & In-Flight Timer Guard (`MOD-034` Mandatory Gate):** Persist mint-time crafting provenance (recipe ID + materials/ingot cost paid) separately from mutable archetype `_definitionId` so editing a JSON recipe cost and running `[ReloadBritanniaData` cannot create ingot/resource duplication exploits. Stage and atomically validate all cross-referenced recipe/loot/archetype JSON before clearing/swapping active catalogs, and guard/invalidate in-flight delayed crafting timers (`CraftItem.CompleteCraft`) across `[ReloadBritanniaData`.
5. **`TraitStore` Round-Trip & Edge-Case Verification (`MOD-035` Mandatory Gate):** Before writing live Phase 5 saves, unit-test `TraitStore` across full save/reload round-trip, `Deleted`, `SkipSerialization` (`TransientInstanceCreature`), and recycled-serial rejection.

---

## 4. Rollback Plan & Reversibility

- **Catalog Removal / Revert:** Removing or reverting files under `Distribution/Data/Britannia/` restores 100% vanilla crafting/loot immediately (and `[ReloadBritanniaData` applies changes live). Any already-minted `DataDriven*` entities in a save degrade gracefully via unknown-`_definitionId` fallback without crashing `World.Load()`.
- **Trait Side-Table Isolation:** Because `TraitStore` writes to its own `<SavePath>/BritanniaTraits/BritanniaTraits.bin` file without altering core `Item`/`Mobile`/`BaseWeapon`/`BaseCreature` serialization versions, disabling or deleting `BritanniaTraits.bin` leaves 100% of core world entities intact and loadable by stock ModernUO.

---

## 5. Advisory Board Verdicts

> **Status:** `Completed — 3/3 Delphi Consensus on Option A + Owner Ratified (2026-11-26)`  
> **Run ID:** `2026-11-26-1827-adr-005-brief` · **Execution Mode:** `tier-1-copilot-sdk-bridge` · **Mode:** `delphi` · **Rounds:** `2`

| Seat | Model / Effort | Recommendation | Confidence (1–10) | Primary Risk Named | Run ID |
| :--- | :--- | :--- | :---: | :--- | :--- |
| `advisor-1-anthropic` (`fable`) | `claude-fable-5.2` (`xhigh`) | **Option A** (gate first live save on fail-closed recipe lookup, host-type granularity, and proven `TraitStore` guard round-trip) | `8` | A type-keyed economic hook outside `Enhance`/`Resmelt` (`Repair`, BODs, vendors, salvage, custom Excelsior scripts) treats all `DataDriven*` items as one CLR type and fails open. | `2026-11-26-1827-adr-005-brief` |
| `advisor-2-openai` (`openai`) | `gpt-6.2-astra` (`xhigh`) | **Option A** (gate first live Phase 5 save on proven trait ownership across snapshot/restore and crafting provenance across reloads) | `8` | Silent trait loss in an otherwise atomic backup if `TraitStore.Serialize` reads live world state newer than the entity snapshot. | `2026-11-26-1827-adr-005-brief` |
| `advisor-3-google` (`gemini`) | `gemini-4-neon` (`high`) | **Option A** (enforce verified snapshot isolation excluding `Deleted`/`SkipSerialization` entities, proven identity binding, and mint-time recipe/refund provenance separated from mutable archetype IDs) | `8` | Missed `entity.GetType()` / `CraftItems.SearchFor(Type)` assumptions across `UOContent` colliding all `DataDriven*` hosts onto one CLR type. | `2026-11-26-1827-adr-005-brief` |

- **Delphi Round 2 Triggered?:** Yes (3/3 consensus at `8 / 8 / 8` confidence).
- **Synthesis Notes:**
  1. *Consensus:* Unanimous 3/3 on **Option A** across all three verified providers.
  2. *Dissent / Nuances:* Zero option dissent; two key advisor assumptions were verified **TRUE** directly against `Projects/Server/` source (`GenericEntityPersistence.cs:264,289,591,646` bit-exact `entity.Created.Ticks` persistence; `World.cs:345-376` frozen main-loop `Persistence.SerializeAll()` quiescence), and three mandatory implementation gates were folded into §3.6 (full `SearchFor`/`GetType` economic audit, mint-time crafting provenance + in-flight timer guard on reload, and `TraitStore` `Deleted`/`SkipSerialization`/serial-reuse round-trip tests).
  3. *Unnamed Risk Classes Captured:* Partial hot-reload state if `CraftSystem` clears before atomic cross-file JSON validation; in-flight `CraftItem.CompleteCraft` timers holding cleared `CraftItem` references across `[ReloadBritanniaData`.
  4. *Assumptions Closed:* Verified `entity.Created.Ticks` persistence and `World.Snapshot()` quiescence directly in source; remaining implementation gates locked for `MOD-034`/`MOD-035`.
- **Owner Ratification:** **Ratified Option A with verified codebase proofs and all panel hardening amendments (2026-11-26).**

---

## 6. Pre-Wave Interface Lock Gate Checklist

Signed off by Coordinator & Owner (`2026-11-26`) before Wave 0B / Phase 5 (`MOD-034`, `MOD-035`):

- [x] `/advisory-board` consultation completed (`2026-11-26-1827-adr-005-brief`, 3/3 Option A) and verdicts + synthesis recorded above.
- [x] Owner explicitly ratified `ADR-005` (two-stage bootstrap, fail-closed `DataDrivenDefinitionId` matching + full `SearchFor`/`GetType` economic audit, mint-time crafting provenance + in-flight timer guard, non-`sealed` `DataDrivenCreature`, and verified `TraitStore` generation guard + `World.Snapshot()` quiescence).
- [x] `MOD-034` and `MOD-035` remain 100% `[UOContent-only]` with zero `Projects/Server/` edits and zero core `[SerializationGenerator]` version bumps.
- [x] `DataDrivenCreature` non-`sealed` contract (using `[SerializationGenerator(0)]`'s auto-generated `public (Serial)` ctor) matches `MOD-036` (`TransientInstanceCreature : DataDrivenCreature` with `SkipSerialization => true`).
- [x] Rollback posture (graceful unknown `_definitionId` fallback + isolated versioned `BritanniaTraits.bin`) verified.
