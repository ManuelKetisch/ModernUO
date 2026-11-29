using System;
using System.Buffers;
using Server.Collections;
using Server.ContextMenus;
using Server.Engines.ModernProtocol;
using Server.Engines.Telegraphs;
using Server.Mobiles;
using Xunit;

namespace Server.Tests.PetProgression;

[Collection("Sequential UOContent Tests")]
public sealed class PetDirectiveTests : IDisposable
{
    private readonly IDisposable _protocolScope;
    private readonly IDisposable _telegraphScope;
    private readonly ModernProtocolTestSession _session;

    public PetDirectiveTests()
    {
        _protocolScope = ModernProtocolRouter.PushTestIsolationScope();
        _telegraphScope = TelegraphZone.PushTestIsolationScope();
        PetDirectiveHandler.RegisterHandlers();
        CompanionOrderHandler.Configure();
        _session = new ModernProtocolTestSession();
    }

    public void Dispose()
    {
        _session.Dispose();
        _telegraphScope.Dispose();
        _protocolScope.Dispose();
    }

    private sealed class TauntImmuneBossStub : TestCreature
    {
        public override bool BardImmune => true;
    }

    private static void PlaceMobile(Mobile m, Point3D loc, Map map)
    {
        var ns = m.NetState;
        m.NetState = null;
        try
        {
            m.MoveToWorld(loc, map);
        }
        finally
        {
            m.NetState = ns;
        }
    }

    private PlayerMobile CreateCombatPlayer(Point3D loc, Map map)
    {
        var pm = _session.Track(new PlayerMobile());
        pm.MoveToWorld(loc, map);
        return pm;
    }

    private BareCreatureStub CreateBarePet(
        PlayerMobile owner,
        Point3D loc,
        Map map,
        string name = "Fenrir",
        int? initMaxLevel = null
    )
    {
        var pet = _session.Track(new BareCreatureStub(World.NewMobile));
        pet.DefaultMobileInit();
        pet.Name = name;
        pet.Tamable = true;
        pet.ControlSlots = 1;
        pet.MinTameSkill = 0.0;
        pet.RangePerception = BaseCreature.DefaultRangePerception;
        pet.RangeFight = 1;
        pet.SetStr(50);
        pet.Hits = pet.HitsMax;
        pet.AI = AIType.AI_Melee;
        if (initMaxLevel.HasValue)
        {
            pet.InitializePetProgression(1, initMaxLevel.Value);
        }

        pet.MoveToWorld(loc, map);
        World.AddEntity(pet);
        Assert.True(pet.SetControlMaster(owner));
        return pet;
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
            if (stream[i] == ModernProtocolPackets.PacketId && stream[i + 3] == ModernProtocolPackets.SubcommandId)
            {
                return true;
            }
        }

        return false;
    }

    private static byte[] BuildDirectiveFrame(Serial petSerial, byte directive, Serial targetSerial, byte roleState)
    {
        var buffer = new byte[PetDirectiveHandler.PacketLength];
        var writer = new SpanWriter(buffer);
        PetDirectiveHandler.WriteFrame(ref writer, petSerial, directive, targetSerial, roleState);
        return buffer;
    }

    private void SendCompanionOrder(CompanionOrderHandler.Command order, params Serial[] pets)
    {
        var payload = new byte[2 + pets.Length * sizeof(uint)];
        var writer = new SpanWriter(payload);
        writer.Write((byte)order);
        writer.Write((byte)pets.Length);
        foreach (var pet in pets)
        {
            writer.Write(pet.Value);
        }

        ModernProtocolTestHelpers.DispatchWireFrame(
            _session.NetState,
            ModernProtocolTestHelpers.BuildEnvelope(ModernProtocolPackets.OpCompanionOrders, payload)
        );
    }

    [Fact]
    public void CompanionKillUsesOneTargetForSelectedPetsAndRespectsPassiveAfterTheTargetIsGone()
    {
        var owner = _session.Player;
        PlaceMobile(owner, new Point3D(300, 300, 0), Map.Felucca);
        ModernProtocolTestHelpers.Negotiate(_session.NetState, ModernClientCaps.Cap_CompanionOrders);

        var first = CreateBarePet(owner, new Point3D(301, 300, 0), Map.Felucca);
        var second = CreateBarePet(owner, new Point3D(301, 301, 0), Map.Felucca);
        var omitted = CreateBarePet(owner, new Point3D(300, 301, 0), Map.Felucca);
        var enemy = _session.NewCreature();
        enemy.MoveToWorld(new Point3D(302, 301, 0), Map.Felucca);
        Assert.True(first.TrySetTacticalDirective(owner, PetTacticalDirective.Passive, notifyOwner: false));

        SendCompanionOrder(CompanionOrderHandler.Command.Kill, first.Serial, second.Serial);
        var cursor = Assert.IsAssignableFrom<Server.Targeting.Target>(owner.Target);
        Assert.Null(first.Combatant);
        Assert.Null(second.Combatant);
        cursor.Invoke(owner, enemy);

        Assert.Same(enemy, first.ControlTarget);
        Assert.Same(enemy, second.ControlTarget);
        Assert.Null(omitted.Combatant);
        Assert.True(first.AIObject.Obey());
        Assert.Equal(OrderType.Attack, first.ControlOrder);
        Assert.Same(enemy, first.Combatant);
        Assert.Equal(PetTacticalDirective.Passive, first.TacticalDirective);

        enemy.Hidden = true;
        Assert.True(first.AIObject.Obey());
        Assert.NotEqual(OrderType.Attack, first.ControlOrder);
        Assert.Null(first.Combatant);
    }

    [Fact]
    public void CompanionTargetRevalidatesOwnershipAndRangeAndKeepsOtherCursorsIntact()
    {
        var owner = _session.Player;
        PlaceMobile(owner, new Point3D(300, 300, 0), Map.Felucca);
        ModernProtocolTestHelpers.Negotiate(_session.NetState, ModernClientCaps.Cap_CompanionOrders);

        var first = CreateBarePet(owner, new Point3D(301, 300, 0), Map.Felucca);
        var second = CreateBarePet(owner, new Point3D(301, 301, 0), Map.Felucca);
        var otherOwner = CreateCombatPlayer(new Point3D(300, 301, 0), Map.Felucca);
        var otherPet = CreateBarePet(otherOwner, new Point3D(301, 302, 0), Map.Felucca);

        first.AIObject.BeginPickTarget(owner, OrderType.Attack);
        var previousCursor = owner.Target;
        SendCompanionOrder(CompanionOrderHandler.Command.Follow, first.Serial);
        Assert.Same(previousCursor, owner.Target);
        owner.Target = null;

        SendCompanionOrder(CompanionOrderHandler.Command.Follow, first.Serial, second.Serial, otherPet.Serial);
        var cursor = Assert.IsAssignableFrom<Server.Targeting.Target>(owner.Target);
        Assert.True(first.SetControlMaster(otherOwner));
        second.MoveToWorld(new Point3D(345, 300, 0), Map.Felucca);
        cursor.Invoke(owner, owner);
        Assert.NotSame(owner, first.ControlTarget);
        Assert.NotSame(owner, second.ControlTarget);
        Assert.NotSame(owner, otherPet.ControlTarget);

        second.MoveToWorld(new Point3D(301, 301, 0), Map.Felucca);
        SendCompanionOrder(CompanionOrderHandler.Command.FollowMe, second.Serial);
        Assert.Equal(OrderType.Follow, second.ControlOrder);
        Assert.Same(owner, second.ControlTarget);
        Assert.Null(owner.Target);
    }

    [Fact]
    public void GoldenWireVectors_MatchCanonicalAdr002Layout()
    {
        // Shared cross-fork Golden Vector A: active DodgeTelegraph with locked level < 10 role.
        byte[] expectedActive =
        [
            0xF0, 0x00, 0x0F, 0xB0, 0x09,
            0x00, 0x00, 0x12, 0x34,
            0x03,
            0x00, 0x00, 0x56, 0x78,
            0xFF
        ];
        var actualActive = BuildDirectiveFrame((Serial)0x00001234u, 3, (Serial)0x00005678u, 0xFF);
        Assert.Equal(expectedActive, actualActive);

        // Shared cross-fork Golden Vector B: TauntHold with unlocked Guardian role (1).
        byte[] expectedUnlocked =
        [
            0xF0, 0x00, 0x0F, 0xB0, 0x09,
            0x00, 0x00, 0xAB, 0xCD,
            0x04,
            0x00, 0x00, 0x00, 0x00,
            0x01
        ];
        var actualUnlocked = BuildDirectiveFrame((Serial)0x0000ABCDu, 4, Serial.Zero, 1);
        Assert.Equal(expectedUnlocked, actualUnlocked);

        // Shared cross-fork Golden Vector C: S -> C release/revoke sentinel (0xFF).
        byte[] expectedRevoke =
        [
            0xF0, 0x00, 0x0F, 0xB0, 0x09,
            0x00, 0x00, 0x12, 0x34,
            0xFF,
            0x00, 0x00, 0x00, 0x00,
            0xFF
        ];
        var actualRevoke = BuildDirectiveFrame(
            (Serial)0x00001234u,
            PetDirectiveHandler.RevokeDirectiveSentinel,
            Serial.Zero,
            PetDirectiveHandler.RoleStateLocked
        );
        Assert.Equal(expectedRevoke, actualRevoke);
    }

    [Fact]
    public void LevelOneDirective_PersistsInPetTrainingOptionsBits0E00_WithoutCorruptingOtherBits()
    {
        var owner = _session.Player;
        PlaceMobile(owner, new Point3D(100, 100, 0), Map.Felucca);

        var pet = CreateBarePet(owner, new Point3D(101, 100, 0), Map.Felucca, initMaxLevel: 45);
        Assert.Equal(1, pet.PetLevel);
        Assert.Equal(PetTacticalDirective.Aggressive, pet.TacticalDirective);
        Assert.Equal(PetDirectiveHandler.RoleStateLocked, pet.AuthoritativePetRoleState);

        // Enable breeding pause (bit 0x100) and verify directive bits 0x0E00 preserve it cleanly.
        Assert.True(pet.TrySetPetBreedingPause(owner, true));
        Assert.True(pet.PetBreedingPauseEnabled);

        Assert.True(pet.TrySetTacticalDirective(owner, PetTacticalDirective.DodgeTelegraph, notifyOwner: false));
        Assert.Equal(PetTacticalDirective.DodgeTelegraph, pet.TacticalDirective);
        Assert.True(pet.PetBreedingPauseEnabled);
        Assert.Equal(PetCombatRole.None, pet.PetRole);

        // Advance to level 10, choose Striker (bits 0xF), and verify directive + breeding pause survive untouched.
        pet.AwardPetExperience(2000);
        Assert.True(pet.PetLevel >= BaseCreature.PetCombatRoleLevel);
        Assert.True(pet.TryChoosePetCombatRole(owner, PetCombatRole.Striker));

        Assert.Equal(PetCombatRole.Striker, pet.PetRole);
        Assert.Equal((byte)PetCombatRole.Striker, pet.AuthoritativePetRoleState);
        Assert.Equal(PetTacticalDirective.DodgeTelegraph, pet.TacticalDirective);
        Assert.True(pet.PetBreedingPauseEnabled);

        Assert.True(pet.TrySetTacticalDirective(owner, PetTacticalDirective.TauntHold, notifyOwner: false));
        Assert.Equal(PetTacticalDirective.TauntHold, pet.TacticalDirective);
        Assert.Equal(PetCombatRole.Striker, pet.PetRole);
        Assert.True(pet.PetBreedingPauseEnabled);
    }

    [Fact]
    public void ClientToServer_EnforcesOwnershipRangeAndDirectiveBounds_AndIgnoresSpoofedRoleState()
    {
        var owner = _session.Player;
        PlaceMobile(owner, new Point3D(150, 150, 0), Map.Felucca);
        ModernProtocolTestHelpers.Negotiate(_session.NetState, ModernClientCaps.Cap_PetDirective);

        var otherNs = _session.CreateAttachedNetState(out var intruder);
        PlaceMobile(intruder, new Point3D(151, 150, 0), Map.Felucca);
        ModernProtocolTestHelpers.Negotiate(otherNs, ModernClientCaps.Cap_PetDirective);

        var pet = CreateBarePet(owner, new Point3D(152, 150, 0), Map.Felucca);
        _session.ClearSendBuffer();
        ModernProtocolTestHelpers.ClearSendBuffer(otherNs);

        // 1. Non-owner cannot alter pet directive.
        ModernProtocolTestHelpers.DispatchWireFrame(
            otherNs,
            BuildDirectiveFrame(pet.Serial, (byte)PetTacticalDirective.Passive, Serial.Zero, 2)
        );
        Assert.Equal(PetTacticalDirective.Aggressive, pet.TacticalDirective);
        Assert.Empty(ModernProtocolTestHelpers.DrainSentBytes(otherNs));

        // 2. Owner sending spoofed roleState=2 (Striker) at level 1: directive applies, roleState stays 0xFF Locked!
        ModernProtocolTestHelpers.DispatchWireFrame(
            _session.NetState,
            BuildDirectiveFrame(pet.Serial, (byte)PetTacticalDirective.Defensive, Serial.Zero, 2)
        );
        Assert.Equal(PetTacticalDirective.Defensive, pet.TacticalDirective);
        Assert.Equal(PetCombatRole.None, pet.PetRole);

        var confirmed = _session.DrainSentBytes();
        Assert.Equal(
            BuildDirectiveFrame(
                pet.Serial,
                (byte)PetTacticalDirective.Defensive,
                Serial.Zero,
                PetDirectiveHandler.RoleStateLocked
            ),
            confirmed
        );

        // 3. Invalid directive (> 4, including 0xFF revoke sentinel) is rejected.
        ModernProtocolTestHelpers.DispatchWireFrame(
            _session.NetState,
            BuildDirectiveFrame(pet.Serial, 5, Serial.Zero, 0xFF)
        );
        ModernProtocolTestHelpers.DispatchWireFrame(
            _session.NetState,
            BuildDirectiveFrame(pet.Serial, PetDirectiveHandler.RevokeDirectiveSentinel, Serial.Zero, 0xFF)
        );
        Assert.Equal(PetTacticalDirective.Defensive, pet.TacticalDirective);
        Assert.Empty(_session.DrainSentBytes());

        // 4. Out-of-range (> 18 tiles) request is rejected.
        pet.MoveToWorld(new Point3D(190, 150, 0), Map.Felucca);
        _session.ClearSendBuffer();
        ModernProtocolTestHelpers.DispatchWireFrame(
            _session.NetState,
            BuildDirectiveFrame(pet.Serial, (byte)PetTacticalDirective.Passive, Serial.Zero, 0xFF)
        );
        Assert.Equal(PetTacticalDirective.Defensive, pet.TacticalDirective);
        Assert.Empty(_session.DrainSentBytes());
    }

    [Fact]
    public void ServerPushTriggers_SyncOnNegotiatedReconnect_ControlMasterChanged_AndLevel10Unlock()
    {
        var owner = _session.Player;
        PlaceMobile(owner, new Point3D(200, 200, 0), Map.Felucca);

        var secondNs = _session.CreateAttachedNetState(out var newOwner);
        PlaceMobile(newOwner, new Point3D(201, 200, 0), Map.Felucca);

        // Create pet before negotiation: stock/un-negotiated client gets zero 0xF0 0xB0 frames.
        var pet = CreateBarePet(owner, new Point3D(202, 200, 0), Map.Felucca);
        pet.TacticalDirective = PetTacticalDirective.Defensive;
        Assert.False(ContainsAnyModernProtocolFrame(_session.DrainSentBytes()));

        // 1. Post-Welcome RegisterNegotiatedHandler pushes 0x09 immediately after 0x02 Welcome.
        ModernProtocolTestHelpers.Negotiate(_session.NetState, ModernClientCaps.Cap_PetDirective, drainWelcome: false);
        var loginBytes = _session.DrainSentBytes();
        Assert.Equal(ModernProtocolPackets.WelcomePacketLength + PetDirectiveHandler.PacketLength, loginBytes.Length);
        var pushedAfterWelcome = loginBytes.AsSpan(ModernProtocolPackets.WelcomePacketLength).ToArray();
        Assert.Equal(
            BuildDirectiveFrame(
                pet.Serial,
                (byte)PetTacticalDirective.Defensive,
                Serial.Zero,
                PetDirectiveHandler.RoleStateLocked
            ),
            pushedAfterWelcome
        );

        // 2. Level-10 PetCombatRole unlock pushes updated authoritative 0x09 (roleState flips from 0xFF -> 0x00).
        pet.AwardPetExperience(2000);
        Assert.True(pet.PetLevel >= BaseCreature.PetCombatRoleLevel);
        var unlockBytes = _session.DrainSentBytes();
        Assert.True(
            ContainsByteSequence(
                unlockBytes,
                BuildDirectiveFrame(
                    pet.Serial,
                    (byte)PetTacticalDirective.Defensive,
                    Serial.Zero,
                    (byte)PetCombatRole.None
                )
            )
        );

        // Choosing Guardian role pushes updated 0x09 (roleState = 1).
        Assert.True(pet.TryChoosePetCombatRole(owner, PetCombatRole.Guardian));
        var roleChosenBytes = _session.DrainSentBytes();
        Assert.True(
            ContainsByteSequence(
                roleChosenBytes,
                BuildDirectiveFrame(
                    pet.Serial,
                    (byte)PetTacticalDirective.Defensive,
                    Serial.Zero,
                    (byte)PetCombatRole.Guardian
                )
            )
        );

        // 3. ControlMasterChangedEvent on transfer: old master receives revoke (0xFF), new master receives sync.
        ModernProtocolTestHelpers.Negotiate(secondNs, ModernClientCaps.Cap_PetDirective);
        ModernProtocolTestHelpers.ClearSendBuffer(secondNs);

        BaseCreature eventPet = null;
        Mobile eventOld = null;
        Mobile eventNew = null;
        void OnChanged(BaseCreature p, Mobile o, Mobile n)
        {
            eventPet = p;
            eventOld = o;
            eventNew = n;
        }

        CreatureEvents.ControlMasterChangedEvent += OnChanged;
        try
        {
            Assert.True(pet.SetControlMaster(newOwner));
            Assert.Same(pet, eventPet);
            Assert.Same(owner, eventOld);
            Assert.Same(newOwner, eventNew);

            Assert.True(
                ContainsByteSequence(
                    _session.DrainSentBytes(),
                    BuildDirectiveFrame(
                        pet.Serial,
                        PetDirectiveHandler.RevokeDirectiveSentinel,
                        Serial.Zero,
                        PetDirectiveHandler.RoleStateLocked
                    )
                )
            );
            Assert.True(
                ContainsByteSequence(
                    ModernProtocolTestHelpers.DrainSentBytes(secondNs),
                    BuildDirectiveFrame(
                        pet.Serial,
                        (byte)PetTacticalDirective.Defensive,
                        Serial.Zero,
                        (byte)PetCombatRole.Guardian
                    )
                )
            );

            // 4. Release sends revoke (0xFF) to newOwner.
            Assert.True(pet.SetControlMaster(null));
            Assert.Same(newOwner, eventOld);
            Assert.Null(eventNew);
            Assert.True(
                ContainsByteSequence(
                    ModernProtocolTestHelpers.DrainSentBytes(secondNs),
                    BuildDirectiveFrame(
                        pet.Serial,
                        PetDirectiveHandler.RevokeDirectiveSentinel,
                        Serial.Zero,
                        PetDirectiveHandler.RoleStateLocked
                    )
                )
            );
        }
        finally
        {
            CreatureEvents.ControlMasterChangedEvent -= OnChanged;
        }
    }

    [Fact]
    public void PassiveDirective_HaltsCombatImmediately_AndRefusesRetaliationAndAcquisition()
    {
        var owner = CreateCombatPlayer(new Point3D(300, 300, 0), Map.Felucca);

        var pet = CreateBarePet(owner, new Point3D(301, 300, 0), Map.Felucca);
        var enemy = _session.NewCreature();
        enemy.MoveToWorld(new Point3D(302, 300, 0), Map.Felucca);

        pet.IssueOrder(OrderType.Attack, owner, enemy);
        Assert.Equal(enemy, pet.Combatant);
        Assert.True(pet.Warmode);

        // Switching to Passive immediately clears Combatant/Warmode and exits Attack order.
        Assert.True(pet.TrySetTacticalDirective(owner, PetTacticalDirective.Passive, notifyOwner: false));
        Assert.Null(pet.Combatant);
        Assert.False(pet.Warmode);
        Assert.NotEqual(OrderType.Attack, pet.ControlOrder);

        // Refuses retaliation and refuses new target acquisition while Passive.
        Assert.False(pet.AIObject.OnAggressiveAction(enemy));
        Assert.Null(pet.Combatant);
        Assert.False(pet.AIObject.AcquireFocusMob(pet.RangePerception, FightMode.Closest, false, false, true));
        Assert.Null(pet.FocusMob);

        // Obey() keeps combat halted even under Guard.
        pet.ControlOrder = OrderType.Guard;
        enemy.Combatant = owner;
        Assert.True(pet.AIObject.Obey());
        Assert.Null(pet.Combatant);
    }

    [Fact]
    public void TauntHoldDirective_PullsAggroOntoPet_AndRespectsBossAndControlledImmunities()
    {
        var owner = CreateCombatPlayer(new Point3D(350, 350, 0), Map.Felucca);

        var pet = CreateBarePet(owner, new Point3D(351, 350, 0), Map.Felucca);

        var monster = _session.NewCreature();
        monster.MoveToWorld(new Point3D(353, 350, 0), Map.Felucca);
        monster.Combatant = owner;

        Assert.True(pet.TrySetTacticalDirective(owner, PetTacticalDirective.TauntHold, monster, notifyOwner: false));
        Assert.Equal(pet, monster.Combatant);
        Assert.Equal(monster, pet.Combatant);

        // Immune boss (BardImmune / Unprovokable) must NOT have its aggro forced by TauntHold.
        var immuneBoss = _session.Track(new TauntImmuneBossStub());
        immuneBoss.MoveToWorld(new Point3D(350, 351, 0), Map.Felucca);
        pet.Combatant = immuneBoss;
        pet.TacticalTarget = immuneBoss;
        immuneBoss.Combatant = owner;

        Assert.False(pet.AIObject.CanTauntTarget(immuneBoss));
        Assert.False(pet.AIObject.TryTauntHoldTarget(ignoreCooldown: true));
        Assert.Equal(owner, immuneBoss.Combatant);

        // Another tamed/controlled pet must NOT be taunted.
        var allyPet = CreateBarePet(owner, new Point3D(350, 351, 0), Map.Felucca, "Shadow");
        Assert.False(pet.AIObject.CanTauntTarget(allyPet));

        // Bystander walker (Player/plain Mobile) must NOT be taunted.
        var bystander = _session.Track(new WalkerStub());
        bystander.MoveToWorld(new Point3D(351, 351, 0), Map.Felucca);
        Assert.False(pet.AIObject.CanTauntTarget(bystander));
    }

    [Fact]
    public void TauntHoldDirective_ContinuesCombatAcrossTicksDuringCooldown_UnderFollowAndStay()
    {
        var owner = CreateCombatPlayer(new Point3D(360, 360, 0), Map.Felucca);

        var pet = CreateBarePet(owner, new Point3D(366, 360, 0), Map.Felucca, "Garm");
        var monster = _session.NewCreature();
        monster.MoveToWorld(new Point3D(368, 360, 0), Map.Felucca);
        monster.Combatant = owner;

        // Under OrderType.Follow (owner 6 tiles away), TauntHold engages and stays in combat during 3s cooldown.
        pet.ControlTarget = owner;
        pet.ControlOrder = OrderType.Follow;
        Assert.True(pet.TrySetTacticalDirective(owner, PetTacticalDirective.TauntHold, monster, notifyOwner: false));
        Assert.Equal(pet, monster.Combatant);
        Assert.Equal(monster, pet.Combatant);

        for (var tick = 0; tick < 4; tick++)
        {
            pet.AIObject.NextMove = Core.TickCount - 1000;
            Assert.True(pet.AIObject.Obey());
            Assert.Equal(monster, pet.Combatant);
            Assert.Equal(ActionType.Combat, pet.AIObject.Action);
            // Pet must advance toward / stay on the monster, never drifting back toward owner at X=360.
            Assert.True(pet.X >= 366);
        }

        // Same continuation holds under OrderType.Stay.
        pet.ControlOrder = OrderType.Stay;
        pet.Combatant = monster;
        for (var tick = 0; tick < 3; tick++)
        {
            pet.AIObject.NextMove = Core.TickCount - 1000;
            Assert.True(pet.AIObject.Obey());
            Assert.Equal(monster, pet.Combatant);
            Assert.Equal(ActionType.Combat, pet.AIObject.Action);
        }
    }

    [Fact]
    public void DodgeTelegraphDirective_AttackingMeleePet_DodgesOutAndHoldsSafePerimeterUntilTelegraphClears()
    {
        var owner = CreateCombatPlayer(new Point3D(415, 410, 0), Map.Felucca);
        var bossLoc = new Point3D(410, 410, 0);
        var boss = _session.NewCreature();
        boss.MoveToWorld(bossLoc, Map.Felucca);

        var pet = CreateBarePet(owner, new Point3D(411, 410, 0), Map.Felucca, "Valkyrie");
        pet.IssueOrder(OrderType.Attack, owner, boss);
        Assert.Equal(boss, pet.Combatant);

        // Spawn a lethal 2-tile circle telegraph centered on the boss (covers both boss and pet at distance 1).
        var zone = TelegraphZone.Spawn(
            Map.Felucca,
            bossLoc,
            TelegraphShape.Circle,
            TelegraphDangerType.Lethal,
            TelegraphPackets.TilesToFx16(2.0),
            0,
            0,
            0,
            5000u
        );
        Assert.NotNull(zone);
        Assert.True(TelegraphZone.IsPointInDanger(Map.Felucca, pet.Location, out _));

        pet.AIObject.NextMove = Core.TickCount - 1000;
        Assert.True(pet.TrySetTacticalDirective(owner, PetTacticalDirective.DodgeTelegraph, notifyOwner: false));

        // 1. Pet exits active telegraph bounds.
        for (var step = 0; step < 8 && TelegraphZone.IsPointInDanger(Map.Felucca, pet.Location, out _); step++)
        {
            pet.AIObject.NextMove = Core.TickCount - 1000;
            pet.AIObject.Obey();
        }

        Assert.False(TelegraphZone.IsPointInDanger(Map.Felucca, pet.Location, out _));
        var safePerimeterLoc = pet.Location;

        // 2. Subsequent Obey() ticks while attacking must hold outside the active telegraph (no yo-yo re-entry!).
        for (var holdTick = 0; holdTick < 5; holdTick++)
        {
            pet.AIObject.NextMove = Core.TickCount - 1000;
            Assert.True(pet.AIObject.Obey());
            Assert.False(TelegraphZone.IsPointInDanger(Map.Felucca, pet.Location, out _));
        }

        Assert.Equal(safePerimeterLoc, pet.Location);

        // 3. Once the telegraph clears, the attacking melee pet resumes advancing toward the boss.
        zone.Cancel();
        pet.AIObject.NextMove = Core.TickCount - 1000;
        Assert.True(pet.AIObject.Obey());
        Assert.True(pet.GetDistanceToSqrt(boss) < safePerimeterLoc.GetDistanceToSqrt(bossLoc));
    }

    [Fact]
    public void MinorGuards_DefensiveClearsStaleCombatant_MountedPetsFilteredOnReconnect_DeadPetRejected()
    {
        var owner = _session.Player;
        PlaceMobile(owner, new Point3D(470, 470, 0), Map.Felucca);

        // 1. Mounted / Map.Internal pet is NOT pushed on reconnect negotiation.
        var mountedPet = CreateBarePet(owner, new Point3D(471, 470, 0), Map.Felucca, "Steed");
        mountedPet.MoveToWorld(Point3D.Zero, Map.Internal);

        var activePet = CreateBarePet(owner, new Point3D(472, 470, 0), Map.Felucca, "Hound");
        _session.ClearSendBuffer();

        ModernProtocolTestHelpers.Negotiate(_session.NetState, ModernClientCaps.Cap_PetDirective, drainWelcome: false);
        var loginBytes = _session.DrainSentBytes();
        Assert.Equal(ModernProtocolPackets.WelcomePacketLength + PetDirectiveHandler.PacketLength, loginBytes.Length);
        Assert.True(
            ContainsByteSequence(
                loginBytes,
                BuildDirectiveFrame(
                    activePet.Serial,
                    (byte)PetTacticalDirective.Aggressive,
                    Serial.Zero,
                    PetDirectiveHandler.RoleStateLocked
                )
            )
        );
        Assert.False(
            ContainsByteSequence(
                loginBytes,
                BuildDirectiveFrame(
                    mountedPet.Serial,
                    (byte)PetTacticalDirective.Aggressive,
                    Serial.Zero,
                    PetDirectiveHandler.RoleStateLocked
                )
            )
        );

        // 2. Defensive engages a threat attacking master within 8 tiles, then clears stale Combatant/Warmode when it leaves.
        var combatOwner = CreateCombatPlayer(new Point3D(480, 480, 0), Map.Felucca);
        var defPet = CreateBarePet(combatOwner, new Point3D(481, 480, 0), Map.Felucca, "Watcher");
        var threat = _session.NewCreature();
        threat.MoveToWorld(new Point3D(484, 480, 0), Map.Felucca);
        threat.Combatant = combatOwner;

        defPet.ControlTarget = combatOwner;
        defPet.ControlOrder = OrderType.Follow;
        defPet.TacticalDirective = PetTacticalDirective.Defensive;

        Assert.True(defPet.AIObject.Obey());
        Assert.Equal(threat, defPet.Combatant);
        Assert.True(defPet.Warmode);

        // Threat retreats beyond 8-tile DefensiveScanRange: Defensive stands down so pet paces back to master.
        threat.MoveToWorld(new Point3D(495, 480, 0), Map.Felucca);
        Assert.True(defPet.AIObject.Obey());
        Assert.Null(defPet.Combatant);
        Assert.False(defPet.Warmode);
        Assert.True(defPet.AIObject.IsPacingToMaster());

        // 3. Dead bonded pet rejects directive changes cleanly.
        defPet.IsDeadPet = true;
        Assert.False(defPet.TrySetTacticalDirective(combatOwner, PetTacticalDirective.Passive, notifyOwner: false));
    }

    [Fact]
    public void DodgeTelegraphDirective_SteersCompanionOutOfActiveTelegraphZoneToSafeTile()
    {
        var owner = _session.Player;
        var origin = new Point3D(400, 400, 0);
        PlaceMobile(owner, new Point3D(406, 400, 0), Map.Felucca);

        var pet = CreateBarePet(owner, origin, Map.Felucca);
        pet.ControlOrder = OrderType.Stay;

        // Spawn a lethal 2-tile radius circle telegraph centered right on the pet.
        var zone = TelegraphZone.Spawn(
            Map.Felucca,
            origin,
            TelegraphShape.Circle,
            TelegraphDangerType.Lethal,
            TelegraphPackets.TilesToFx16(2.0),
            0,
            0,
            0,
            5000u
        );
        Assert.NotNull(zone);
        Assert.True(TelegraphZone.IsPointInDanger(Map.Felucca, pet.Location, out _));

        // Activate DodgeTelegraph and advance AI movement ticks until the pet exits danger.
        pet.AIObject.NextMove = Core.TickCount - 1000;
        Assert.True(pet.TrySetTacticalDirective(owner, PetTacticalDirective.DodgeTelegraph, notifyOwner: false));

        for (var step = 0; step < 8 && TelegraphZone.IsPointInDanger(Map.Felucca, pet.Location, out _); step++)
        {
            pet.AIObject.NextMove = Core.TickCount - 1000;
            pet.AIObject.Obey();
        }

        Assert.NotEqual(origin, pet.Location);
        Assert.False(TelegraphZone.IsPointInDanger(Map.Felucca, pet.Location, out _));
        zone.Cancel();
    }

    [Fact]
    public void StockClientParity_SpeechAndContextMenu_ToggleAllFiveDirectives()
    {
        var owner = _session.Player;
        PlaceMobile(owner, new Point3D(450, 450, 0), Map.Felucca);

        var pet = CreateBarePet(owner, new Point3D(451, 450, 0), Map.Felucca, "Koda");

        // Named speech commands set all 5 directives cleanly.
        (string phrase, PetTacticalDirective expected)[] namedCases =
        [
            ("Koda defensive", PetTacticalDirective.Defensive),
            ("Koda passive", PetTacticalDirective.Passive),
            ("Koda dodge", PetTacticalDirective.DodgeTelegraph),
            ("Koda taunt", PetTacticalDirective.TauntHold),
            ("Koda aggressive", PetTacticalDirective.Aggressive),
            ("all dodge telegraph", PetTacticalDirective.DodgeTelegraph),
            ("all passive", PetTacticalDirective.Passive)
        ];

        for (var i = 0; i < namedCases.Length; i++)
        {
            var args = new SpeechEventArgs(owner, namedCases[i].phrase, MessageType.Regular, 0, []);
            pet.AIObject.OnSpeech(args);
            Assert.True(args.Handled);
            Assert.Equal(namedCases[i].expected, pet.TacticalDirective);
        }

        // Context menu entry cycles cleanly through all 5 directives for the ControlMaster.
        pet.TacticalDirective = PetTacticalDirective.Aggressive;
        PetTacticalDirective[] expectedCycle =
        [
            PetTacticalDirective.Defensive,
            PetTacticalDirective.Passive,
            PetTacticalDirective.DodgeTelegraph,
            PetTacticalDirective.TauntHold,
            PetTacticalDirective.Aggressive
        ];

        for (var i = 0; i < expectedCycle.Length; i++)
        {
            var entries = PooledRefList<ContextMenuEntry>.Create();
            try
            {
                pet.AIObject.GetContextMenuEntries(owner, ref entries);

                BaseAI.TacticalDirectiveEntry directiveEntry = null;
                for (var j = 0; j < entries.Count; j++)
                {
                    if (entries[j] is BaseAI.TacticalDirectiveEntry found)
                    {
                        directiveEntry = found;
                        break;
                    }
                }

                Assert.NotNull(directiveEntry);
                Assert.Equal(expectedCycle[i], directiveEntry.NextDirective);
                directiveEntry.OnClick(owner, pet);
                Assert.Equal(expectedCycle[i], pet.TacticalDirective);
            }
            finally
            {
                entries.Dispose();
            }
        }
    }
}
