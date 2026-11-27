using System;
using System.Buffers;
using System.Collections.Generic;
using Server.Engines.ModernProtocol;
using Server.Items;
using Server.Mobiles;
using Server.Network;
using Server.Spells;
using Xunit;

namespace Server.Tests.ModernProtocol;

[Collection("Sequential UOContent Tests")]
public sealed class CombatEventTests : IDisposable
{
    // Shared golden wire vectors (ADR-002 §3.3) — mirrored verbatim in CrossUO L1 tests.
    // 0x08 CombatEvent Fire Crit: seq=1, src=0x00000042, dst=0x00001337, amount=128, type=2 (Crit), elem=1 (Fire), flags=0x0005 (PetOwned | Overkill)
    private static readonly byte[] GoldenFireCritBytes =
    [
        0xF0, 0x00, 0x19, 0xB0, 0x08,
        0x00, 0x00, 0x00, 0x01,
        0x00, 0x00, 0x00, 0x42,
        0x00, 0x00, 0x13, 0x37,
        0x00, 0x00, 0x00, 0x80,
        0x02,
        0x01,
        0x00, 0x05
    ];

    // 0x08 CombatEvent Emerald Heal: seq=2, src=0x00000042, dst=0x00000042, amount=45, type=1 (Heal), elem=5 (Direct), flags=0x0000
    private static readonly byte[] GoldenHealBytes =
    [
        0xF0, 0x00, 0x19, 0xB0, 0x08,
        0x00, 0x00, 0x00, 0x02,
        0x00, 0x00, 0x00, 0x42,
        0x00, 0x00, 0x00, 0x42,
        0x00, 0x00, 0x00, 0x2D,
        0x01,
        0x05,
        0x00, 0x00
    ];

    // 0x08 CombatEvent Block: seq=3, src=0x00000099, dst=0x00000042, amount=0, type=5 (Block), elem=0 (Physical), flags=0x0000
    private static readonly byte[] GoldenBlockBytes =
    [
        0xF0, 0x00, 0x19, 0xB0, 0x08,
        0x00, 0x00, 0x00, 0x03,
        0x00, 0x00, 0x00, 0x99,
        0x00, 0x00, 0x00, 0x42,
        0x00, 0x00, 0x00, 0x00,
        0x05,
        0x00,
        0x00, 0x00
    ];

    private readonly IDisposable _isolationScope;
    private readonly ModernProtocolTestSession _session;

    public CombatEventTests()
    {
        _isolationScope = ModernProtocolRouter.PushTestIsolationScope();
        CombatEventEmitter.ResetScopeStackForTesting();
        _session = new ModernProtocolTestSession();
    }

    public void Dispose()
    {
        CombatEventEmitter.ResetScopeStackForTesting();
        _session.Dispose();
        _isolationScope.Dispose();
    }

    [Fact]
    public void WireWriter_MatchesSharedGoldenByteVectors_AndMasksReservedFlags()
    {
        var critBuf = new byte[CombatEventEmitter.PacketLength];
        var critWriter = new SpanWriter(critBuf);
        CombatEventEmitter.WriteCombatEventFrame(
            ref critWriter,
            1u,
            (Serial)0x00000042u,
            (Serial)0x00001337u,
            128,
            CombatEventType.Crit,
            CombatEventElement.Fire,
            CombatEventFlags.PetOwned | CombatEventFlags.Overkill | (CombatEventFlags)0xFFF8
        );
        Assert.Equal(GoldenFireCritBytes, critBuf);

        var healBuf = new byte[CombatEventEmitter.PacketLength];
        var healWriter = new SpanWriter(healBuf);
        CombatEventEmitter.WriteCombatEventFrame(
            ref healWriter,
            2u,
            (Serial)0x00000042u,
            (Serial)0x00000042u,
            45,
            CombatEventType.Heal,
            CombatEventElement.Direct,
            CombatEventFlags.None
        );
        Assert.Equal(GoldenHealBytes, healBuf);

        var blockBuf = new byte[CombatEventEmitter.PacketLength];
        var blockWriter = new SpanWriter(blockBuf);
        CombatEventEmitter.WriteCombatEventFrame(
            ref blockWriter,
            3u,
            (Serial)0x00000099u,
            (Serial)0x00000042u,
            0,
            CombatEventType.Block,
            CombatEventElement.Physical,
            CombatEventFlags.None
        );
        Assert.Equal(GoldenBlockBytes, blockBuf);
    }

    [Fact]
    public void NestedWeaponAndAosScope_MergesCritAndElement_AcrossCreatureAndPlayerOnDamage()
    {
        var origin = new Point3D(1500, 1500, 0);
        PlaceMobile(_session.Player, origin, Map.Felucca);
        _session.Player.RawStr = 100;
        _session.Player.Hits = 100;

        var creature = _session.NewCreature();
        PlaceMobile(creature, new Point3D(1501, 1500, 0), Map.Felucca);
        creature.SetHits(200);
        creature.Hits = 200;

        Assert.NotNull(ModernProtocolTestHelpers.Negotiate(_session.NetState, ModernClientCaps.Cap_CombatEvent));
        CombatEventEmitter.ResetSequenceForTesting(_session.NetState);
        ModernProtocolTestHelpers.ClearSendBuffer(_session.NetState);

        // Nested BaseWeapon (Crit + Dot flag) -> AOS.Damage (100% Fire) hitting BaseCreature.OnDamage
        using (CombatEventEmitter.BeginWeaponHitScope(creature, _session.Player, isCrit: true, CombatEventFlags.Dot))
        {
            AOS.Damage(creature, _session.Player, 40, true, 0, 100, 0, 0, 0);
        }

        Assert.Equal(0, CombatEventEmitter.ActiveScopeDepth);

        var raw = ModernProtocolTestHelpers.DrainSentBytes(_session.NetState);
        var events = ExtractCombatEvents(raw);
        Assert.Single(events);

        var evt = events[0];
        Assert.Equal(1u, evt.EventSeq);
        Assert.Equal(_session.Player.Serial, evt.SourceSerial);
        Assert.Equal(creature.Serial, evt.TargetSerial);
        Assert.Equal(40, evt.Amount);
        Assert.Equal(CombatEventType.Crit, evt.EventType);
        Assert.Equal(CombatEventElement.Fire, evt.Element);
        Assert.Equal(CombatEventFlags.Dot, evt.Flags);

        // Now verify PlayerMobile.OnDamage consumes a Cold damage scope cleanly
        using (CombatEventEmitter.BeginDamageScope(_session.Player, creature, CombatEventElement.Cold))
        {
            _session.Player.Damage(25, creature);
        }

        Assert.Equal(0, CombatEventEmitter.ActiveScopeDepth);

        var playerEvents = ExtractCombatEvents(ModernProtocolTestHelpers.DrainSentBytes(_session.NetState));
        Assert.Single(playerEvents);
        Assert.Equal(2u, playerEvents[0].EventSeq);
        Assert.Equal(creature.Serial, playerEvents[0].SourceSerial);
        Assert.Equal(_session.Player.Serial, playerEvents[0].TargetSerial);
        Assert.Equal(25, playerEvents[0].Amount);
        Assert.Equal(CombatEventType.Damage, playerEvents[0].EventType);
        Assert.Equal(CombatEventElement.Cold, playerEvents[0].Element);
    }

    [Fact]
    public void ReflectDamage_DoesNotStealOuterCritAndElementScope()
    {
        var origin = new Point3D(1500, 1500, 0);
        PlaceMobile(_session.Player, origin, Map.Felucca);
        _session.Player.RawStr = 120;
        _session.Player.Hits = 120;

        var defenderNs = _session.CreateAttachedNetState(out var defender);
        PlaceMobile(defender, new Point3D(1501, 1500, 0), Map.Felucca);
        defender.RawStr = 120;
        defender.Hits = 120;

        Assert.NotNull(ModernProtocolTestHelpers.Negotiate(_session.NetState, ModernClientCaps.Cap_CombatEvent));
        Assert.NotNull(ModernProtocolTestHelpers.Negotiate(defenderNs, ModernClientCaps.Cap_CombatEvent));
        CombatEventEmitter.ResetSequenceForTesting(_session.NetState);
        CombatEventEmitter.ResetSequenceForTesting(defenderNs);
        ModernProtocolTestHelpers.ClearSendBuffer(_session.NetState);
        ModernProtocolTestHelpers.ClearSendBuffer(defenderNs);

        // Simulate AOS.Damage reflect path inside an active outer weapon Crit scope:
        // Outer scope is keyed to (target=defender, source=attacker).
        // Reflected damage calls attacker.Damage(reflect, defender) with flipped (target=attacker, source=defender).
        using (CombatEventEmitter.BeginWeaponHitScope(defender, _session.Player, isCrit: true))
        {
            // Reflected physical hit back onto attacker must NOT consume or inherit the Crit scope.
            _session.Player.Damage(12, defender);

            // Actual weapon hit into AOS.Damage (Energy) MUST still inherit Crit from the outer scope.
            using (CombatEventEmitter.BeginDamageScope(defender, _session.Player, CombatEventElement.Energy))
            {
                defender.Damage(35, _session.Player);
            }
        }

        Assert.Equal(0, CombatEventEmitter.ActiveScopeDepth);

        var attackerEvents = ExtractCombatEvents(ModernProtocolTestHelpers.DrainSentBytes(_session.NetState));
        Assert.Equal(2, attackerEvents.Count);

        // First event: reflected damage onto attacker -> Damage / Physical (not Crit!)
        Assert.Equal(defender.Serial, attackerEvents[0].SourceSerial);
        Assert.Equal(_session.Player.Serial, attackerEvents[0].TargetSerial);
        Assert.Equal(12, attackerEvents[0].Amount);
        Assert.Equal(CombatEventType.Damage, attackerEvents[0].EventType);
        Assert.Equal(CombatEventElement.Physical, attackerEvents[0].Element);

        // Second event: main weapon hit onto defender -> Crit / Energy preserved!
        Assert.Equal(_session.Player.Serial, attackerEvents[1].SourceSerial);
        Assert.Equal(defender.Serial, attackerEvents[1].TargetSerial);
        Assert.Equal(35, attackerEvents[1].Amount);
        Assert.Equal(CombatEventType.Crit, attackerEvents[1].EventType);
        Assert.Equal(CombatEventElement.Energy, attackerEvents[1].Element);
    }

    [Fact]
    public void EarlyExitAndException_UnconditionallyPopScope_AndDirectDamageFallsBackToPhysical()
    {
        var origin = new Point3D(1500, 1500, 0);
        PlaceMobile(_session.Player, origin, Map.Felucca);
        _session.Player.RawStr = 100;
        _session.Player.Hits = 100;

        Assert.NotNull(ModernProtocolTestHelpers.Negotiate(_session.NetState, ModernClientCaps.Cap_CombatEvent));
        ModernProtocolTestHelpers.ClearSendBuffer(_session.NetState);

        // Early exit with zero/cancelled damage
        using (CombatEventEmitter.BeginWeaponHitScope(_session.Player, null, isCrit: true))
        {
            Assert.Equal(1, CombatEventEmitter.ActiveScopeDepth);
            _session.Player.Damage(0, null);
        }

        Assert.Equal(0, CombatEventEmitter.ActiveScopeDepth);

        // Exception inside scope must still pop unconditionally
        Assert.Throws<InvalidOperationException>(new Action(() =>
        {
            using (CombatEventEmitter.BeginDamageScope(_session.Player, null, CombatEventElement.Poison, CombatEventType.Crit))
            {
                Assert.Equal(1, CombatEventEmitter.ActiveScopeDepth);
                throw new InvalidOperationException("simulated abort");
            }
        }));

        Assert.Equal(0, CombatEventEmitter.ActiveScopeDepth);

        // Subsequent direct m.Damage() (e.g. poison tick / trap / bleed) must fall back cleanly to Damage / Physical
        _session.Player.Damage(15, null);

        var events = ExtractCombatEvents(ModernProtocolTestHelpers.DrainSentBytes(_session.NetState));
        Assert.Single(events);
        Assert.Equal(Serial.Zero, events[0].SourceSerial);
        Assert.Equal(_session.Player.Serial, events[0].TargetSerial);
        Assert.Equal(15, events[0].Amount);
        Assert.Equal(CombatEventType.Damage, events[0].EventType);
        Assert.Equal(CombatEventElement.Physical, events[0].Element);
    }

    [Fact]
    public void Heals_SpellHelperBandageAndPotion_EmitEmeraldHealForActualHpRestored()
    {
        var origin = new Point3D(1500, 1500, 0);
        PlaceMobile(_session.Player, origin, Map.Felucca);
        _session.Player.RawStr = 100;
        _session.Player.Hits = 50;

        Assert.NotNull(ModernProtocolTestHelpers.Negotiate(_session.NetState, ModernClientCaps.Cap_CombatEvent));
        ModernProtocolTestHelpers.ClearSendBuffer(_session.NetState);

        // 1. SpellHelper.Heal restores 20 HP
        SpellHelper.Heal(20, _session.Player, _session.Player, false);
        var spellHealEvents = ExtractCombatEvents(ModernProtocolTestHelpers.DrainSentBytes(_session.NetState));
        Assert.Single(spellHealEvents);
        Assert.Equal(CombatEventType.Heal, spellHealEvents[0].EventType);
        Assert.Equal(CombatEventElement.Direct, spellHealEvents[0].Element);
        Assert.Equal(20, spellHealEvents[0].Amount);

        // 2. BaseHealPotion restores capped HP (70 -> 100 => 30 or potion roll)
        _session.Player.Hits = 80;
        var potion = _session.TrackItem(new GreaterHealPotion());
        potion.DoHeal(_session.Player);
        var potionEvents = ExtractCombatEvents(ModernProtocolTestHelpers.DrainSentBytes(_session.NetState));
        Assert.Single(potionEvents);
        Assert.Equal(CombatEventType.Heal, potionEvents[0].EventType);
        Assert.InRange(potionEvents[0].Amount, 1, 20);

        // 3. Full HP heal emits zero events
        _session.Player.Hits = _session.Player.HitsMax;
        SpellHelper.Heal(25, _session.Player, _session.Player, false);
        Assert.Empty(ExtractCombatEvents(ModernProtocolTestHelpers.DrainSentBytes(_session.NetState)));

        // 4. BandageContext.BeginHeal emits optional 0x04 Cooldown (category=2 Bandage)
        _session.Player.Hits = 60;
        var ctx = BandageContext.BeginHeal(_session.Player, _session.Player);
        Assert.NotNull(ctx);
        ctx.StopHeal();
    }

    [Fact]
    public void MissAndBlockCallouts_AndStockClientZeroBytesInvariant()
    {
        var origin = new Point3D(1500, 1500, 0);
        PlaceMobile(_session.Player, origin, Map.Felucca);
        _session.Player.RawStr = 100;
        _session.Player.Hits = 100;

        var stockNs = _session.CreateAttachedNetState(out var stockPlayer);
        PlaceMobile(stockPlayer, new Point3D(1501, 1500, 0), Map.Felucca);
        stockPlayer.RawStr = 100;
        stockPlayer.Hits = 100;

        Assert.NotNull(ModernProtocolTestHelpers.Negotiate(_session.NetState, ModernClientCaps.Cap_CombatEvent));
        ModernProtocolTestHelpers.ClearSendBuffer(_session.NetState);
        ModernProtocolTestHelpers.ClearSendBuffer(stockNs);

        var weapon = _session.TrackItem(new Longsword());
        weapon.OnMiss(_session.Player, stockPlayer);
        CombatEventEmitter.EmitBlock(stockPlayer, _session.Player);

        var negotiatedEvents = ExtractCombatEvents(ModernProtocolTestHelpers.DrainSentBytes(_session.NetState));
        Assert.Equal(2, negotiatedEvents.Count);

        Assert.Equal(CombatEventType.Miss, negotiatedEvents[0].EventType);
        Assert.Equal(0, negotiatedEvents[0].Amount);
        Assert.Equal(_session.Player.Serial, negotiatedEvents[0].SourceSerial);
        Assert.Equal(stockPlayer.Serial, negotiatedEvents[0].TargetSerial);

        Assert.Equal(CombatEventType.Block, negotiatedEvents[1].EventType);
        Assert.Equal(0, negotiatedEvents[1].Amount);
        Assert.Equal(stockPlayer.Serial, negotiatedEvents[1].SourceSerial);
        Assert.Equal(_session.Player.Serial, negotiatedEvents[1].TargetSerial);

        // Stock client must NEVER receive any 0xF0 0xB0 0x08 frame
        Assert.Empty(ExtractCombatEvents(ModernProtocolTestHelpers.DrainSentBytes(stockNs)));
    }

    [Fact]
    public void ControlledPetDelivery_SetsPetOwnedFlag_AndMasksHiddenSource()
    {
        var origin = new Point3D(1500, 1500, 0);
        PlaceMobile(_session.Player, origin, Map.Felucca);

        var pet = _session.NewCreature();
        PlaceMobile(pet, new Point3D(1501, 1500, 0), Map.Felucca);
        pet.SetHits(200);
        pet.Hits = 200;
        pet.Controlled = true;
        pet.ControlMaster = _session.Player;

        var hiddenAttacker = _session.NewCreature();
        PlaceMobile(hiddenAttacker, new Point3D(1502, 1500, 0), Map.Felucca);
        hiddenAttacker.Hidden = true;

        Assert.NotNull(ModernProtocolTestHelpers.Negotiate(_session.NetState, ModernClientCaps.Cap_CombatEvent));
        ModernProtocolTestHelpers.ClearSendBuffer(_session.NetState);

        pet.Damage(22, hiddenAttacker);

        var events = ExtractCombatEvents(ModernProtocolTestHelpers.DrainSentBytes(_session.NetState));
        Assert.Single(events);
        Assert.Equal(Serial.Zero, events[0].SourceSerial);
        Assert.Equal(pet.Serial, events[0].TargetSerial);
        Assert.Equal(22, events[0].Amount);
        Assert.True((events[0].Flags & CombatEventFlags.PetOwned) != 0);
    }

    private static void PlaceMobile(Mobile m, Point3D location, Map map)
    {
        var ns = m.NetState;
        m.NetState = null;
        m.MoveToWorld(location, map);
        m.NetState = ns;
    }

    private static List<DecodedCombatEvent> ExtractCombatEvents(byte[] buffer)
    {
        var results = new List<DecodedCombatEvent>();
        for (var i = 0; i + CombatEventEmitter.PacketLength <= buffer.Length; i++)
        {
            if (buffer[i] == ModernProtocolPackets.PacketId
                && buffer[i + 1] == 0x00
                && buffer[i + 2] == CombatEventEmitter.PacketLength
                && buffer[i + 3] == ModernProtocolPackets.SubcommandId
                && buffer[i + 4] == ModernProtocolPackets.OpCombatEvent)
            {
                var reader = new SpanReader(buffer.AsSpan(i + ModernProtocolPackets.EnvelopeHeaderSize, CombatEventEmitter.PayloadSize));
                var seq = reader.ReadUInt32();
                var src = (Serial)reader.ReadUInt32();
                var dst = (Serial)reader.ReadUInt32();
                var amount = reader.ReadInt32();
                var type = (CombatEventType)reader.ReadByte();
                var elem = (CombatEventElement)reader.ReadByte();
                var flags = (CombatEventFlags)reader.ReadUInt16();

                results.Add(new DecodedCombatEvent(seq, src, dst, amount, type, elem, flags));
                i += CombatEventEmitter.PacketLength - 1;
            }
        }

        return results;
    }

    private readonly record struct DecodedCombatEvent(
        uint EventSeq,
        Serial SourceSerial,
        Serial TargetSerial,
        int Amount,
        CombatEventType EventType,
        CombatEventElement Element,
        CombatEventFlags Flags
    );
}
