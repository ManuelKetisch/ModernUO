using System;
using System.Buffers;
using System.Collections.Generic;
using Server.Engines.Instances;
using Server.Engines.ModernProtocol;
using Server.Engines.Telegraphs;
using Server.Items;
using Server.Mobiles;
using Server.Spells;
using Server.Tests.Network;
using Xunit;

namespace Server.Tests.Instances;

[Collection("Sequential UOContent Tests")]
public sealed class InstanceManagerTests : IDisposable
{
    // Shared cross-fork Golden Vector A (matches C++14 InstanceHud L1 test verbatim):
    // instanceId=0x0003, state=1(Active), scalingTier=3, difficultyScalar=150(0x96),
    // elapsedMs=120000(0x0001D4C0), remainingMs=1700000(0x0019F0A0),
    // objectivesMask=0x0007, bossPhase=2
    private static readonly byte[] GoldenActiveFrame =
    [
        0xF0, 0x00, 0x15, 0xB0, 0x0A,
        0x00, 0x03,
        0x01,
        0x03,
        0x96,
        0x00, 0x01, 0xD4, 0xC0,
        0x00, 0x19, 0xF0, 0xA0,
        0x00, 0x07,
        0x02
    ];

    // Shared cross-fork Golden Vector B: Completed
    private static readonly byte[] GoldenCompletedFrame =
    [
        0xF0, 0x00, 0x15, 0xB0, 0x0A,
        0x01, 0x02,
        0x02,
        0x01,
        0x64,
        0x00, 0x04, 0x93, 0xE0,
        0x00, 0x00, 0xEA, 0x60,
        0x00, 0x0F,
        0x03
    ];

    // Shared cross-fork Golden Vector C: None / Exit
    private static readonly byte[] GoldenExitFrame =
    [
        0xF0, 0x00, 0x15, 0xB0, 0x0A,
        0x00, 0x00,
        0x00,
        0x00,
        0x00,
        0x00, 0x00, 0x00, 0x00,
        0x00, 0x00, 0x00, 0x00,
        0x00, 0x00,
        0x00
    ];

    private readonly IDisposable _protocolScope;
    private readonly IDisposable _telegraphScope;
    private readonly ModernProtocolTestSession _session;

    public InstanceManagerTests()
    {
        _protocolScope = ModernProtocolRouter.PushTestIsolationScope();
        _telegraphScope = TelegraphZone.PushTestIsolationScope();
        InstanceManager.ResetAllForTesting();
        CodexRegistry.ClearAllForTesting();
        InstanceStatusHandler.RegisterHandlers();
        _session = new ModernProtocolTestSession();
        _session.NetState.Account = new MockAccount();
        InstanceManager.EnsureInitialized();
    }

    public void Dispose()
    {
        InstanceManager.ResetAllForTesting();
        CodexRegistry.ClearAllForTesting();
        _session.Dispose();
        _telegraphScope.Dispose();
        _protocolScope.Dispose();
    }

    private static byte[] BuildInstanceStatusFrame(in InstanceStatusSnapshot snapshot)
    {
        var buffer = new byte[InstanceStatusHandler.PacketLength];
        var writer = new SpanWriter(buffer);
        InstanceStatusHandler.WriteFrame(ref writer, in snapshot);
        return buffer;
    }

    private static bool ContainsByteSequence(byte[] haystack, byte[] needle)
    {
        if (needle.Length == 0 || haystack.Length < needle.Length)
        {
            return false;
        }

        for (var i = 0; i <= haystack.Length - needle.Length; i++)
        {
            if (haystack.AsSpan(i, needle.Length).SequenceEqual(needle))
            {
                return true;
            }
        }

        return false;
    }

    private static bool ContainsAnyModernProtocolFrame(byte[] stream)
    {
        for (var i = 0; i + 4 < stream.Length; i++)
        {
            if (stream[i] == ModernProtocolPackets.PacketId &&
                stream[i + 3] == ModernProtocolPackets.SubcommandId)
            {
                return true;
            }
        }

        return false;
    }

    private static List<byte[]> ExtractModernFrames(byte[] stream, byte opcode)
    {
        var frames = new List<byte[]>();
        for (var i = 0; i + 4 < stream.Length; i++)
        {
            if (stream[i] != ModernProtocolPackets.PacketId ||
                stream[i + 3] != ModernProtocolPackets.SubcommandId ||
                stream[i + 4] != opcode)
            {
                continue;
            }

            var len = (stream[i + 1] << 8) | stream[i + 2];
            if (len >= ModernProtocolPackets.EnvelopeHeaderSize && i + len <= stream.Length)
            {
                frames.Add(stream.AsSpan(i, len).ToArray());
                i += len - 1;
            }
        }

        return frames;
    }

    private BaseCreature CreatePet(PlayerMobile owner, Point3D loc, Map map, bool bonded, bool isPackAnimal = false)
    {
        BaseCreature pet;
        if (isPackAnimal)
        {
            pet = _session.Track(new PackHorse());
        }
        else
        {
            var stub = _session.Track(new BareCreatureStub(World.NewMobile));
            stub.DefaultMobileInit();
            stub.Name = bonded ? "BondedWolf" : "UnbondedWolf";
            stub.Tamable = true;
            stub.ControlSlots = 1;
            stub.MinTameSkill = 0.0;
            stub.SetStr(50);
            stub.Hits = stub.HitsMax;
            stub.AI = AIType.AI_Melee;
            World.AddEntity(stub);
            pet = stub;
        }

        pet.MoveToWorld(loc, map);
        Assert.True(pet.SetControlMaster(owner));
        pet.IsBonded = bonded;
        return pet;
    }

    [Fact]
    public void VoidSlots_MatchVerifiedMalasCoordinates_AndStartupInvariantsRejectInvalidLayouts()
    {
        Assert.NotNull(Map.Malas);
        Assert.Equal(2560, Map.Malas.Width);
        Assert.Equal(2048, Map.Malas.Height);

        Assert.Equal(4, InstanceManager.VoidSlots.Length);
        Assert.Equal(new Rectangle2D(64, 832, 128, 128), InstanceManager.VoidSlots[0]);
        Assert.Equal(new Rectangle2D(64, 1024, 128, 128), InstanceManager.VoidSlots[1]);
        Assert.Equal(new Rectangle2D(64, 1216, 128, 128), InstanceManager.VoidSlots[2]);
        Assert.Equal(new Rectangle2D(256, 1280, 128, 128), InstanceManager.VoidSlots[3]);

        // Valid layout passes bounds and non-overlap checks.
        InstanceManager.ValidateSlotLayout(Map.Malas, InstanceManager.VoidSlots);

        // Out-of-bounds slot must fail startup invariant.
        Rectangle2D[] outOfBounds =
        [
            new Rectangle2D(2500, 1980, 128, 128)
        ];
        Assert.Throws<InvalidOperationException>(() => InstanceManager.ValidateSlotLayout(Map.Malas, outOfBounds));

        // Overlapping slots must fail startup invariant.
        Rectangle2D[] overlapping =
        [
            new Rectangle2D(64, 832, 128, 128),
            new Rectangle2D(128, 896, 128, 128)
        ];
        Assert.Throws<InvalidOperationException>(() => InstanceManager.ValidateSlotLayout(Map.Malas, overlapping));
    }

    [Fact]
    public void TransientTileBudget_Enforces1500PerSlotLimit_PhasedPlacement_AndSkipSerialization()
    {
        var player = _session.Player;
        player.MoveToWorld(new Point3D(1434, 1699, 0), Map.Trammel);

        // 1501 tiles exceeds hard per-slot cap and must be rejected.
        var oversizedTiles = new InstanceTileBlueprint[InstanceManager.MaxTransientTilesPerSlot + 1];
        for (var i = 0; i < oversizedTiles.Length; i++)
        {
            oversizedTiles[i] = new InstanceTileBlueprint(i % 128, i / 128, 0, 0x051A);
        }

        var oversizedBlueprint = new InstanceBlueprint(
            1,
            "oversized_crypt",
            "Oversized Crypt",
            new Point3D(16, 16, 0),
            600_000,
            1,
            0,
            oversizedTiles,
            []
        );

        Assert.False(InstanceManager.TryStartInstance(oversizedBlueprint, [player], out _, out var err, placeSynchronously: true));
        Assert.Contains("1500", err);

        // Phased placement places in chunks without flooding 1 burst, and every tile sets SkipSerialization = true.
        var phasedTiles = new InstanceTileBlueprint[320];
        for (var i = 0; i < phasedTiles.Length; i++)
        {
            phasedTiles[i] = new InstanceTileBlueprint(i % 64, i / 64, 0, 0x051A);
        }

        var phasedBlueprint = new InstanceBlueprint(
            2,
            "phased_crypt",
            "Phased Crypt",
            new Point3D(16, 16, 0),
            600_000,
            1,
            0,
            phasedTiles,
            []
        );

        Assert.True(
            InstanceManager.TryStartInstance(
                phasedBlueprint,
                [player],
                out var active,
                out var startErr,
                placeSynchronously: false,
                placementChunkSize: 100
            )
        );
        Assert.Null(startErr);
        Assert.Equal(100, active.PlacedTileCount);
        Assert.False(active.IsPlacementComplete);

        Assert.Equal(100, InstanceManager.StepPendingPlacement(active.SlotIndex, 100));
        Assert.Equal(200, active.PlacedTileCount);
        Assert.Equal(100, InstanceManager.StepPendingPlacement(active.SlotIndex, 100));
        Assert.Equal(20, InstanceManager.StepPendingPlacement(active.SlotIndex, 100));
        Assert.True(active.IsPlacementComplete);
        Assert.Equal(320, active.PlacedTileCount);

        var inspected = 0;
        foreach (var tile in Map.Malas.GetItemsInBounds<TransientDungeonTile>(active.SlotBounds))
        {
            Assert.True(tile.SkipSerialization);
            inspected++;
        }

        Assert.Equal(320, inspected);
    }

    [Fact]
    public void SoloVsThreePlayerScaling_AndBossDeathFlow_UpdateCodexAndEmit0x0A()
    {
        long nowTick = 100_000;
        InstanceManager.TickProvider = () => nowTick;

        // Solo run
        var soloPlayer = _session.Player;
        soloPlayer.MoveToWorld(new Point3D(1434, 1699, 0), Map.Trammel);
        ModernProtocolTestHelpers.Negotiate(_session.NetState, ModernClientCaps.Cap_InstanceStatus);

        var bossPhases = new[]
        {
            new BossPhaseDefinition(1, 1.0),
            new BossPhaseDefinition(2, 0.5)
        };

        var blueprint = new InstanceBlueprint(
            3,
            "obsidian_vault",
            "Obsidian Vault",
            new Point3D(20, 20, 0),
            1_800_000,
            1,
            0x0001,
            [new InstanceTileBlueprint(20, 20, 0, 0x051A)],
            [
                new InstanceSpawnBlueprint(
                    "britannia_ash_raider",
                    24,
                    24,
                    0,
                    IsBoss: true,
                    BossCodexId: "obsidian_warden",
                    ObjectiveBit: 0,
                    BossPhases: bossPhases
                )
            ]
        );

        Assert.True(InstanceManager.TryStartInstance(blueprint, [soloPlayer], out var soloInst, out _, placeSynchronously: true));
        Assert.Single(soloInst.SpawnedCreatures);
        var soloBoss = soloInst.SpawnedCreatures[0];
        Assert.True(soloBoss.SkipSerialization);
        var soloHitsMax = soloBoss.HitsMax;
        var soloDamageMax = soloBoss.DamageMax;
        var soloTier = soloInst.ScalingTier;

        // Advance boss to phase 2 via BossEncounterController -> pushes 0x0A phase=2
        _session.ClearSendBuffer();
        soloBoss.Hits = soloBoss.HitsMax / 2;
        Assert.True(soloBoss.EncounterController.EvaluatePhaseTransitions());
        Assert.Equal((byte)2, soloInst.BossPhase);

        var phaseFrames = ExtractModernFrames(_session.DrainSentBytes(), ModernProtocolPackets.OpInstanceStatus);
        Assert.NotEmpty(phaseFrames);
        var phaseReader = new SpanReader(phaseFrames[^1].AsSpan(5));
        Assert.True(InstanceStatusHandler.TryReadPayload(ref phaseReader, out var phaseSnap));
        Assert.Equal((byte)2, phaseSnap.BossPhase);
        Assert.Equal(InstanceWireState.Active, phaseSnap.State);

        // Kill boss after 45s -> advances objective, awards Codex, emits 0x0A Completed
        nowTick += 45_000;
        _session.ClearSendBuffer();
        soloBoss.Kill();

        Assert.Equal(InstanceWireState.Completed, soloInst.State);
        Assert.Equal((ushort)0x0001, soloInst.ObjectivesMask);
        Assert.Equal(1, CodexRegistry.GetBossKillCount(soloPlayer.Serial, "obsidian_warden"));
        Assert.Equal(1, CodexRegistry.GetInstanceClearCount(soloPlayer.Serial, "obsidian_vault"));
        Assert.Equal(45_000, CodexRegistry.GetBestClearTimeMs(soloPlayer.Serial, "obsidian_vault"));

        var clearFrames = ExtractModernFrames(_session.DrainSentBytes(), ModernProtocolPackets.OpInstanceStatus);
        Assert.NotEmpty(clearFrames);
        var clearReader = new SpanReader(clearFrames[^1].AsSpan(5));
        Assert.True(InstanceStatusHandler.TryReadPayload(ref clearReader, out var clearSnap));
        Assert.Equal(InstanceWireState.Completed, clearSnap.State);
        Assert.Equal((uint)45_000, clearSnap.ElapsedMs);

        // Teardown solo slot, then launch 3-player run and assert scaling increases HP, damage, and tier.
        InstanceManager.TeardownSlot(soloInst.SlotIndex);

        var p1 = _session.NewPlayer();
        var p2 = _session.NewPlayer();
        var p3 = _session.NewPlayer();
        p1.MoveToWorld(new Point3D(1434, 1699, 0), Map.Trammel);
        p2.MoveToWorld(new Point3D(1435, 1699, 0), Map.Trammel);
        p3.MoveToWorld(new Point3D(1436, 1699, 0), Map.Trammel);

        Assert.True(InstanceManager.TryStartInstance(blueprint, [p1, p2, p3], out var partyInst, out _, placeSynchronously: true));
        var partyBoss = partyInst.SpawnedCreatures[0];
        Assert.True(partyBoss.SkipSerialization);
        Assert.True(partyBoss.HitsMax > soloHitsMax);
        Assert.True(partyBoss.DamageMax > soloDamageMax);
        Assert.True(partyInst.ScalingTier > soloTier);
    }

    [Fact]
    public void InstanceReturnStore_SaveReload_PostLoadAndLoginRecovery_EvacuatePlayersAndAllPets()
    {
        var returnLoc = new Point3D(1500, 1620, 10);
        var slot0 = InstanceManager.VoidSlots[0];
        var insideSlotLoc = new Point3D(slot0.X + 32, slot0.Y + 32, 0);

        // Player 1: offline (Map.Internal) with LogoutMap = Malas inside slot + bonded pet + unbonded pet + pack horse
        var offlinePlayer = _session.NewPlayer();
        offlinePlayer.MoveToWorld(insideSlotLoc, Map.Malas);
        var bondedPet = CreatePet(offlinePlayer, insideSlotLoc, Map.Malas, bonded: true);
        var unbondedPet = CreatePet(offlinePlayer, insideSlotLoc, Map.Malas, bonded: false);
        var packHorse = CreatePet(offlinePlayer, insideSlotLoc, Map.Malas, bonded: false, isPackAnimal: true);

        offlinePlayer.LogoutMap = Map.Malas;
        offlinePlayer.LogoutLocation = insideSlotLoc;
        offlinePlayer.MoveToWorld(Point3D.Zero, Map.Internal);

        InstanceReturnStore.RecordReturn(
            offlinePlayer,
            [bondedPet.Serial, unbondedPet.Serial, packHorse.Serial],
            Map.Trammel,
            returnLoc,
            0
        );

        // Round-trip InstanceReturnStore via GenericPersistence Serialize/Deserialize.
        var persistence = new InstanceReturnStore();
        try
        {
            var writer = new BufferWriter(true);
            persistence.Serialize(writer);
            // Serialize must be read-only (entry still present).
            Assert.Equal(1, InstanceReturnStore.Count);

            InstanceReturnStore.ClearAllForTesting();
            Assert.Equal(0, InstanceReturnStore.Count);

            var reader = new BufferReader(writer.Buffer.AsSpan(0, (int)writer.Position).ToArray());
            persistence.Deserialize(reader);
            Assert.Equal(writer.Position, reader.Position);
            Assert.Equal(1, InstanceReturnStore.Count);

            // PostDeserialize sweeps via World.FindMobile (zero World.Mobiles iteration).
            persistence.PostDeserialize();

            Assert.Equal(Map.Trammel, offlinePlayer.LogoutMap);
            Assert.Equal(returnLoc, offlinePlayer.LogoutLocation);
            Assert.Equal(Map.Trammel, bondedPet.Map);
            Assert.Equal(returnLoc, bondedPet.Location);
            Assert.Equal(Map.Trammel, unbondedPet.Map);
            Assert.Equal(returnLoc, unbondedPet.Location);
            Assert.Equal(Map.Trammel, packHorse.Map);
            Assert.Equal(returnLoc, packHorse.Location);
            Assert.Equal(0, InstanceReturnStore.Count);
        }
        finally
        {
            persistence.Unregister();
        }

        // Player 2: logs in while stranded inside slot 1 with no stored return record -> falls back to Britain Bank.
        var slot1 = InstanceManager.VoidSlots[1];
        var strandedLoc = new Point3D(slot1.X + 20, slot1.Y + 20, 0);
        var loginPlayer = _session.Player;
        loginPlayer.MoveToWorld(strandedLoc, Map.Malas);
        var loginUnbondedPet = CreatePet(loginPlayer, strandedLoc, Map.Malas, bonded: false);
        var loginBondedPet = CreatePet(loginPlayer, strandedLoc, Map.Malas, bonded: true);
        var loginPackHorse = CreatePet(loginPlayer, strandedLoc, Map.Malas, bonded: false, isPackAnimal: true);

        InstanceManager.OnPlayerLogin(loginPlayer);

        var expectedFallbackMap = InstanceReturnStore.ResolveFallbackMap();
        Assert.Equal(expectedFallbackMap, loginPlayer.Map);
        Assert.Equal(InstanceReturnStore.BritainBankFallbackLocation, loginPlayer.Location);
        Assert.Equal(expectedFallbackMap, loginUnbondedPet.Map);
        Assert.Equal(InstanceReturnStore.BritainBankFallbackLocation, loginUnbondedPet.Location);
        Assert.Equal(expectedFallbackMap, loginBondedPet.Map);
        Assert.Equal(InstanceReturnStore.BritainBankFallbackLocation, loginBondedPet.Location);
        Assert.Equal(expectedFallbackMap, loginPackHorse.Map);
        Assert.Equal(InstanceReturnStore.BritainBankFallbackLocation, loginPackHorse.Location);
    }

    [Fact]
    public void BoundedSpatialCorpseAndLootRecovery_MovesLootToBankBox_AndLeavesZeroTransientEntities()
    {
        var player = _session.Player;
        var returnLoc = new Point3D(1434, 1699, 0);
        player.MoveToWorld(returnLoc, Map.Trammel);
        var bank = player.BankBox;
        Assert.NotNull(bank);

        var blueprint = new InstanceBlueprint(
            7,
            "sunken_hall",
            "Sunken Hall",
            new Point3D(12, 12, 0),
            600_000,
            1,
            0,
            [
                new InstanceTileBlueprint(10, 10, 0, 0x051A),
                new InstanceTileBlueprint(11, 10, 0, 0x051A),
                new InstanceTileBlueprint(12, 10, 0, 0x051A)
            ],
            [new InstanceSpawnBlueprint("britannia_ash_raider", 14, 14, 0)]
        );

        Assert.True(InstanceManager.TryStartInstance(blueprint, [player], out var active, out _, placeSynchronously: true));
        Assert.Equal(4, InstanceManager.CountTransientEntitiesInSlot(active.SlotIndex));

        var slotPos = new Point3D(active.SlotBounds.X + 12, active.SlotBounds.Y + 12, 0);

        // Place a player Corpse with loot + a slain pack-animal Corpse + a ground-dropped stack-merging Gold pile.
        var existingBankGold = _session.TrackItem(new Gold(100));
        bank.DropItem(existingBankGold);

        var corpseSword = _session.TrackItem(new Longsword());
        var corpse = _session.TrackItem(new Corpse(player, []));
        corpse.DropItem(corpseSword);
        corpse.MoveToWorld(slotPos, Map.Malas);

        var packHorse = CreatePet(player, slotPos, Map.Malas, bonded: false, isPackAnimal: true);
        var packLoot = _session.TrackItem(new Dagger());
        var packCorpse = _session.TrackItem(new Corpse(packHorse, []));
        packCorpse.DropItem(packLoot);
        packCorpse.MoveToWorld(new Point3D(slotPos.X + 2, slotPos.Y, 0), Map.Malas);

        var groundGold = _session.TrackItem(new Gold(250));
        groundGold.MoveToWorld(new Point3D(slotPos.X + 1, slotPos.Y, 0), Map.Malas);

        var recoveredCount = InstanceManager.TeardownSlot(active.SlotIndex);

        Assert.Equal(3, recoveredCount);
        Assert.Equal(bank, corpseSword.Parent);
        Assert.Equal(bank, packLoot.Parent);
        // Gold stack-merged (or converted via AccountGold) into BankBox without spawning a stray recovery chest!
        Assert.True(groundGold.Parent == bank || groundGold.Deleted);
        if (groundGold.Deleted && !existingBankGold.Deleted)
        {
            Assert.Equal(350, existingBankGold.Amount);
        }

        var strayChests = 0;
        foreach (var item in Map.Trammel.GetItemsInRange<MetalChest>(returnLoc, 2))
        {
            if (item.Name == "Instance Recovery Chest")
            {
                strayChests++;
            }
        }

        Assert.Equal(0, strayChests);
        Assert.True(corpse.Deleted);
        Assert.True(packCorpse.Deleted);
        Assert.Equal(0, InstanceManager.CountTransientEntitiesInSlot(active.SlotIndex));
        Assert.Equal(Map.Trammel, player.Map);
        Assert.Equal(returnLoc, player.Location);
    }

    [Fact]
    public void MultiObjectiveInstance_ClearsOnlyWhenFinalNonBossObjectiveDies_AndRecordsCodexOnce()
    {
        long nowTick = 200_000;
        InstanceManager.TickProvider = () => nowTick;

        var player = _session.Player;
        player.MoveToWorld(new Point3D(1434, 1699, 0), Map.Trammel);
        ModernProtocolTestHelpers.Negotiate(_session.NetState, ModernClientCaps.Cap_InstanceStatus);

        var blueprint = new InstanceBlueprint(
            12,
            "twin_seal_sanctum",
            "Twin Seal Sanctum",
            new Point3D(16, 16, 0),
            900_000,
            1,
            0x0003, // Requires BOTH bit 0 (boss) and bit 1 (non-boss warden)
            [new InstanceTileBlueprint(16, 16, 0, 0x051A)],
            [
                new InstanceSpawnBlueprint(
                    "britannia_ash_raider",
                    20,
                    20,
                    0,
                    IsBoss: true,
                    BossCodexId: "sanctum_archon",
                    ObjectiveBit: 0
                ),
                new InstanceSpawnBlueprint(
                    "britannia_ash_raider",
                    22,
                    22,
                    0,
                    IsBoss: false,
                    ObjectiveBit: 1
                )
            ]
        );

        Assert.True(InstanceManager.TryStartInstance(blueprint, [player], out var active, out _, placeSynchronously: true));
        Assert.Equal(2, active.SpawnedCreatures.Count);
        var boss = active.SpawnedCreatures[0];
        var nonBossObjective = active.SpawnedCreatures[1];

        // 1. Boss dies first -> boss kill recorded, but instance NOT cleared yet because bit 1 remains.
        nowTick += 20_000;
        _session.ClearSendBuffer();
        boss.Kill();

        Assert.Equal(InstanceWireState.Active, active.State);
        Assert.Equal((ushort)0x0001, active.ObjectivesMask);
        Assert.Equal(1, CodexRegistry.GetBossKillCount(player.Serial, "sanctum_archon"));
        Assert.Equal(0, CodexRegistry.GetInstanceClearCount(player.Serial, "twin_seal_sanctum"));

        // 2. Non-boss objective dies last -> instance transitions to Completed & Codex clear recorded once!
        nowTick += 15_000;
        _session.ClearSendBuffer();
        nonBossObjective.Kill();

        Assert.Equal(InstanceWireState.Completed, active.State);
        Assert.Equal((ushort)0x0003, active.ObjectivesMask);
        Assert.Equal(1, CodexRegistry.GetBossKillCount(player.Serial, "sanctum_archon"));
        Assert.Equal(1, CodexRegistry.GetInstanceClearCount(player.Serial, "twin_seal_sanctum"));
        Assert.Equal(35_000, CodexRegistry.GetBestClearTimeMs(player.Serial, "twin_seal_sanctum"));

        var frames = ExtractModernFrames(_session.DrainSentBytes(), ModernProtocolPackets.OpInstanceStatus);
        Assert.NotEmpty(frames);
        var reader = new SpanReader(frames[^1].AsSpan(5));
        Assert.True(InstanceStatusHandler.TryReadPayload(ref reader, out var snap));
        Assert.Equal(InstanceWireState.Completed, snap.State);
        Assert.Equal((ushort)0x0003, snap.ObjectivesMask);
        Assert.Equal((uint)35_000, snap.ElapsedMs);
    }

    [Fact]
    public void InstanceDungeonRegion_BlocksAllTravelMarkingAndHousing()
    {
        var player = _session.Player;
        var slot0 = InstanceManager.VoidSlots[0];
        var insideLoc = new Point3D(slot0.X + 10, slot0.Y + 10, 0);
        player.MoveToWorld(insideLoc, Map.Malas);

        var region = InstanceManager.GetSlotRegion(0);
        Assert.NotNull(region);
        Assert.Same(region, Region.Find(insideLoc, Map.Malas));

        Assert.False(region.AllowHousing(player, insideLoc));

        Assert.False(region.CheckTravel(player, insideLoc, TravelCheckType.RecallFrom, out _));
        Assert.False(region.CheckTravel(player, insideLoc, TravelCheckType.RecallTo, out _));
        Assert.False(region.CheckTravel(player, insideLoc, TravelCheckType.GateFrom, out _));
        Assert.False(region.CheckTravel(player, insideLoc, TravelCheckType.GateTo, out _));
        Assert.False(region.CheckTravel(player, insideLoc, TravelCheckType.Mark, out _));
        Assert.False(region.CheckTravel(player, insideLoc, TravelCheckType.TeleportTo, out _));

        // SacredJourney routes through SpellHelper.CheckTravel(RecallFrom/RecallTo)
        Assert.False(SpellHelper.CheckTravel(player, Map.Malas, insideLoc, TravelCheckType.RecallFrom, out _));
        Assert.False(SpellHelper.CheckTravel(player, Map.Malas, insideLoc, TravelCheckType.RecallTo, out _));

        // GameMaster override still allowed for travel
        player.AccessLevel = AccessLevel.GameMaster;
        Assert.True(region.CheckTravel(player, insideLoc, TravelCheckType.RecallFrom, out _));
    }

    [Fact]
    public void CodexRegistry_SaveReload_RoundTripsKillsClearsBestTimeAndRareDiscoveries()
    {
        var player = _session.Player;
        CodexRegistry.RecordBossKill(player, "ash_lord", 95_000);
        CodexRegistry.RecordBossKill(player, "ash_lord", 72_000);
        CodexRegistry.RecordInstanceClear(player, "ashen_citadel", 95_000, 2);
        CodexRegistry.RecordInstanceClear(player, "ashen_citadel", 72_000, 4);
        Assert.True(CodexRegistry.RecordRareLootDiscovery(player, "relic_ember_blade"));
        Assert.False(CodexRegistry.RecordRareLootDiscovery(player, "relic_ember_blade"));

        var persistence = new CodexRegistry();
        try
        {
            var writer = new BufferWriter(true);
            persistence.Serialize(writer);

            CodexRegistry.ClearAllForTesting();
            Assert.Equal(0, CodexRegistry.ProfileCount);

            var reader = new BufferReader(writer.Buffer.AsSpan(0, (int)writer.Position).ToArray());
            persistence.Deserialize(reader);
            Assert.Equal(writer.Position, reader.Position);

            Assert.Equal(2, CodexRegistry.GetBossKillCount(player.Serial, "ash_lord"));
            Assert.Equal(2, CodexRegistry.GetInstanceClearCount(player.Serial, "ashen_citadel"));
            Assert.Equal(72_000, CodexRegistry.GetBestClearTimeMs(player.Serial, "ashen_citadel"));
            Assert.True(CodexRegistry.HasDiscoveredRareLoot(player.Serial, "relic_ember_blade"));

            Assert.True(CodexRegistry.TryGetProfile(player.Serial, out var profile));
            Assert.Equal(4, profile.InstanceClears["ashen_citadel"].HighestScalingTier);

            var summary = CodexRegistry.FormatClassicSummary(player.Serial);
            Assert.Contains("1 dungeon(s) cleared", summary);
            Assert.Contains("1:12", summary);
        }
        finally
        {
            persistence.Unregister();
        }
    }

    [Fact]
    public void InstanceStatus0x0A_GoldenFrames_PostWelcomeSync_AndZeroBytesToStockClients()
    {
        // 1. Exact golden byte vectors matching C++14 CrossUO L1 test byte-for-byte.
        var snapA = new InstanceStatusSnapshot(3, InstanceWireState.Active, 3, 150, 120_000, 1_700_000, 0x0007, 2);
        var snapB = new InstanceStatusSnapshot(0x0102, InstanceWireState.Completed, 1, 100, 300_000, 60_000, 0x000F, 3);
        var snapC = new InstanceStatusSnapshot(0, InstanceWireState.None, 0, 0, 0, 0, 0, 0);

        Assert.Equal(GoldenActiveFrame, BuildInstanceStatusFrame(in snapA));
        Assert.Equal(GoldenCompletedFrame, BuildInstanceStatusFrame(in snapB));
        Assert.Equal(GoldenExitFrame, BuildInstanceStatusFrame(in snapC));

        // 2. Active instance with 1 negotiated modern client + 1 stock client (never negotiates).
        long nowTick = 500_000;
        InstanceManager.TickProvider = () => nowTick;

        var modernPlayer = _session.Player;
        modernPlayer.MoveToWorld(new Point3D(1434, 1699, 0), Map.Trammel);
        ModernProtocolTestHelpers.Negotiate(_session.NetState, ModernClientCaps.Cap_InstanceStatus);

        var stockNs = _session.CreateAttachedNetState(out var stockPlayer);
        stockNs.Account = new MockAccount();
        stockPlayer.MoveToWorld(new Point3D(1435, 1699, 0), Map.Trammel);
        ModernProtocolTestHelpers.ClearSendBuffer(stockNs);
        _session.ClearSendBuffer();

        var blueprint = new InstanceBlueprint(
            9,
            "crypt_of_echoes",
            "Crypt of Echoes",
            new Point3D(16, 16, 0),
            900_000,
            1,
            0x0001,
            [new InstanceTileBlueprint(16, 16, 0, 0x051A)],
            []
        );

        Assert.True(
            InstanceManager.TryStartInstance(blueprint, [modernPlayer, stockPlayer], out var active, out _, placeSynchronously: true)
        );

        // Modern client received 0x0A Active; stock client received ZERO 0xF0 0xB0 frames!
        var modernEntryFrames = ExtractModernFrames(_session.DrainSentBytes(), ModernProtocolPackets.OpInstanceStatus);
        Assert.Single(modernEntryFrames);
        var entryReader = new SpanReader(modernEntryFrames[0].AsSpan(5));
        Assert.True(InstanceStatusHandler.TryReadPayload(ref entryReader, out var entrySnap));
        Assert.Equal((ushort)9, entrySnap.InstanceId);
        Assert.Equal(InstanceWireState.Active, entrySnap.State);

        var stockEntryBytes = ModernProtocolTestHelpers.DrainSentBytes(stockNs);
        Assert.False(ContainsAnyModernProtocolFrame(stockEntryBytes));

        // 3. Reconnect simulation: clear session -> re-send 0x01 Hello -> post-Welcome RegisterNegotiatedHandler pushes 0x0A!
        nowTick += 12_000;
        ModernProtocolRouter.ClearSession(_session.NetState);
        _session.ClearSendBuffer();

        ModernProtocolTestHelpers.Negotiate(
            _session.NetState,
            ModernClientCaps.Cap_InstanceStatus,
            drainWelcome: false
        );

        var reconnectBytes = _session.DrainSentBytes();
        var reconnectFrames = ExtractModernFrames(reconnectBytes, ModernProtocolPackets.OpInstanceStatus);
        Assert.Single(reconnectFrames);
        var reconReader = new SpanReader(reconnectFrames[0].AsSpan(5));
        Assert.True(InstanceStatusHandler.TryReadPayload(ref reconReader, out var reconSnap));
        Assert.Equal((ushort)9, reconSnap.InstanceId);
        Assert.Equal(InstanceWireState.Active, reconSnap.State);
        Assert.Equal((uint)12_000, reconSnap.ElapsedMs);
        Assert.Equal((uint)888_000, reconSnap.RemainingMs);

        // 4. Teardown pushes exact GoldenExitFrame to modern client and zero 0xF0 0xB0 frames to stock client.
        _session.ClearSendBuffer();
        ModernProtocolTestHelpers.ClearSendBuffer(stockNs);
        InstanceManager.TeardownSlot(active.SlotIndex);

        Assert.True(ContainsByteSequence(_session.DrainSentBytes(), GoldenExitFrame));
        Assert.False(ContainsAnyModernProtocolFrame(ModernProtocolTestHelpers.DrainSentBytes(stockNs)));
    }
}
