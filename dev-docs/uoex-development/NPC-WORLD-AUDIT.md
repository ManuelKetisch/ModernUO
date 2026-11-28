# Town NPC audit

Sign in with a Game Master or Owner account. Run `[AuditRegion` in a town, or
`[AuditRegion Jhelom` from anywhere on the same facet. **Next** and **Previous**
move between findings.

- **Start and refill existing** restarts an eligible stopped single-entry
  spawner and fills its empty slot. **Refill existing** fills one eligible
  entry on a running spawner. The repair keeps the spawner and its other live
  NPCs. Disabled, invalid, blocked, full, and ambiguous entries show a reason
  and stay available for manual review.
- **Add NPC and save placement** creates the missing NPC at the selected
  tile. **Next tile** cycles through up to three valid options. The review
  shows shelter and walking distance into interaction range.

If a service is absent from the results, stand on public ground near the shop
and run `[AddPackSpawn AnimalTrainer` or supply another town vendor type. The
review chooses the exact tile.

## How the audit chooses a tile

The audit reads ModernUO's map statics, live signs, `Data/signs.cfg`, and
`Data/NpcAudit/services.json`. It checks nearby NPCs and spawner entries on
the same facet, within the same town and floor band. Jhelom has an explicit
public approach and stable footprint on Trammel and Felucca. Other sign-based
findings infer an approach from nearby standing surfaces.

The placement must fit on a spawnable surface. The audit uses the same
movement collision checks as a walking player and requires a route ending
within two tiles and in line of sight of the NPC. It keeps the search local
and models opening unlocked public doors. Locked doors and private property
block the public route. The ranking
prefers cover, the sign's floor, proximity, and shorter walks. Approval checks
the current spawner, terrain, and route again.

Approved additions go to `Data/NpcAudit/placements.json` in the server's
distribution. Keep this file with the shard's managed data. Existing-spawner
repairs persist through the normal world save. On startup the managed
placement file restores a missing spawner if its tile is still valid and
there is no equivalent nearby NPC or spawner. Both canonical Jhelom vendor
packs place their original trainer spawners at `(1435, 3821, 0)`. Startup moves
those same spawners and their owned trainers from the older counter tile.

## Verification

Run the `NpcAuditTests` filter in `Projects/UOContent.Tests` with the standard
[build and test commands](README.md#build-and-test). The tests cover stopped
and disabled spawners, an otherwise spawnable tile enclosed by walls,
duplicate prevention, and rollback after a failed write.

For real terrain, set `MODERNUO_NPC_AUDIT_ASSETS` to the absolute paths of
`runtime/ModernUO-maps` and `runtime/UO_Classic`, joined with the platform path
separator. Run `JhelomContractsPlaceWorkingAnimalTrainersOnBothRealFacets` in
a fresh test process. It walks a regular player to both a repaired trainer
and a newly added trainer on each facet, pays for training, and verifies
the skill increase and duplicate prevention on retry.

A disposable full-server check exercised an existing-spawner repair on
Trammel and a managed addition on Felucca. Before and after a normal save
and restart, each facet had one trainer and one spawner with the original
mobile serial and spawner GUID. A player walked from the public approach
and gained 5.0 Animal Taming for 50 gold on each facet on both boots.

## Live CrossUO verification

On November 28, 2026, the launcher deployed the audit and migrated the existing
Jhelom trainer spawners in place. CrossUO rendered the named audit and confirmed
the trainer service was present on both Trammel and Felucca. The owner character
opened the public door, walked inside, and received a stabling prompt on each
facet. Paid Animal Taming and duplicate checks were exercised on the disposable
shard.

## Later slices

| Slice | Scope |
| --- | --- |
| Pack audit | Compare active spawn packs with a disposable shard save and export the six diagnostic categories. Report missing evidence explicitly. |
| Pack reconciliation | Introduce an opt-in manifest, preserve existing pack GUIDs, and require explicit type migrations. Start with named town packs before expanding to dungeons. |
| Full verification | Index CrossUO body assets and check save reload, AI and loot behavior, and real terrain for each new mobile. |
| Content backlog | Review unresolved references against local source evidence. Create one narrow ticket per role or creature family. |
| Visual review | Add a disposable gallery and CrossUO sign-off after the server-side checks pass. |
