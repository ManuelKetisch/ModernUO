using System;
using System.Buffers;
using System.Collections.Generic;
using Server.Engines.ModernProtocol;
using Server.Items;
using Server.Mobiles;
using Server.Spells;
using Server.Spells.Bushido;
using Server.Spells.Third;
using Xunit;

namespace Server.Tests.ModernProtocol;

[Collection("Sequential UOContent Tests")]
public sealed class CastAndCooldownSyncTests : IDisposable
{
    // Shared golden wire vectors (ADR-002 §3.3) — mirrored verbatim in CrossUO L1 tests.
    // 0x03 CastBar Start: serial=0x00000123, state=0 (Start), spellId=17 (Fireball), rem=2000, total=2000, flags=0x01 (Interruptible)
    private static readonly byte[] GoldenCastBarStartBytes =
    [
        0xF0, 0x00, 0x15, 0xB0, 0x03,
        0x00, 0x00, 0x01, 0x23,
        0x00,
        0x00, 0x11,
        0x00, 0x00, 0x07, 0xD0,
        0x00, 0x00, 0x07, 0xD0,
        0x01
    ];

    // 0x03 CastBar Interrupt: serial=0x00000123, state=3 (Interrupt), spellId=17, rem=0 (forced), total=2000, flags=0x01
    private static readonly byte[] GoldenCastBarInterruptBytes =
    [
        0xF0, 0x00, 0x15, 0xB0, 0x03,
        0x00, 0x00, 0x01, 0x23,
        0x03,
        0x00, 0x11,
        0x00, 0x00, 0x00, 0x00,
        0x00, 0x00, 0x07, 0xD0,
        0x01
    ];

    // 0x04 Cooldown Potion: category=1 (Potion), actionId=16 (PotionEffect.HealGreater), rem=10000, total=10000
    private static readonly byte[] GoldenPotionCooldownBytes =
    [
        0xF0, 0x00, 0x10, 0xB0, 0x04,
        0x01,
        0x00, 0x10,
        0x00, 0x00, 0x27, 0x10,
        0x00, 0x00, 0x27, 0x10
    ];

    // 0x04 Cooldown Ability: category=4 (Ability), actionId=1 (WeaponAbility.ArmorIgnore), rem=3000, total=3000
    private static readonly byte[] GoldenAbilityCooldownBytes =
    [
        0xF0, 0x00, 0x10, 0xB0, 0x04,
        0x04,
        0x00, 0x01,
        0x00, 0x00, 0x0B, 0xB8,
        0x00, 0x00, 0x0B, 0xB8
    ];

    private readonly IDisposable _isolationScope;
    private readonly ModernProtocolTestSession _session;

    public CastAndCooldownSyncTests()
    {
        _isolationScope = ModernProtocolRouter.PushTestIsolationScope();
        _session = new ModernProtocolTestSession();
        if (SpellRegistry.GetRegistryNumber(typeof(FireballSpell)) < 0)
        {
            Server.Spells.Initializer.Configure();
        }
    }

    public void Dispose()
    {
        _session.Dispose();
        _isolationScope.Dispose();
    }

    [Fact]
    public void WireWriters_MatchSharedGoldenByteVectors()
    {
        var startBuf = new byte[CastAndCooldownSync.CastBarPacketLength];
        var startWriter = new SpanWriter(startBuf);
        CastAndCooldownSync.WriteCastBarFrame(
            ref startWriter,
            (Serial)0x00000123u,
            CastBarState.Start,
            17,
            2000u,
            2000u,
            CastBarFlags.Interruptible
        );
        Assert.Equal(GoldenCastBarStartBytes, startBuf);

        // Interrupt must force remainingMs=0 and mask reserved flags bits 2..7 to zero.
        var interruptBuf = new byte[CastAndCooldownSync.CastBarPacketLength];
        var interruptWriter = new SpanWriter(interruptBuf);
        CastAndCooldownSync.WriteCastBarFrame(
            ref interruptWriter,
            (Serial)0x00000123u,
            CastBarState.Interrupt,
            17,
            999u,
            2000u,
            (CastBarFlags)0xFD
        );
        Assert.Equal(GoldenCastBarInterruptBytes, interruptBuf);

        var potionBuf = new byte[CastAndCooldownSync.CooldownPacketLength];
        var potionWriter = new SpanWriter(potionBuf);
        CastAndCooldownSync.WriteCooldownFrame(
            ref potionWriter,
            CooldownCategory.Potion,
            (ushort)PotionEffect.HealGreater,
            10000u,
            10000u
        );
        Assert.Equal(GoldenPotionCooldownBytes, potionBuf);

        var abilityBuf = new byte[CastAndCooldownSync.CooldownPacketLength];
        var abilityWriter = new SpanWriter(abilityBuf);
        CastAndCooldownSync.WriteCooldownFrame(
            ref abilityWriter,
            CooldownCategory.Ability,
            WeaponAbility.GetAbilityId(WeaponAbility.ArmorIgnore),
            3000u,
            3000u
        );
        Assert.Equal(GoldenAbilityCooldownBytes, abilityBuf);
    }

    [Fact]
    public void BroadcastCastBar_DeliversToSelfAndNearbyVisibleNegotiatedClientsOnly()
    {
        var origin = new Point3D(1500, 1500, 0);
        PlacePlayer(_session.Player, origin, Map.Felucca);
        Assert.NotNull(ModernProtocolTestHelpers.Negotiate(_session.NetState, ModernClientCaps.Cap_CastBar));

        var nearbyNegotiatedNs = _session.CreateAttachedNetState(out var nearbyNegotiated);
        PlacePlayer(nearbyNegotiated, new Point3D(1504, 1500, 0), Map.Felucca);
        Assert.NotNull(ModernProtocolTestHelpers.Negotiate(nearbyNegotiatedNs, ModernClientCaps.Cap_CastBar));

        var nearbyNoCapNs = _session.CreateAttachedNetState(out var nearbyNoCap);
        PlacePlayer(nearbyNoCap, new Point3D(1503, 1502, 0), Map.Felucca);
        Assert.NotNull(ModernProtocolTestHelpers.Negotiate(nearbyNoCapNs, ModernClientCaps.Cap_Cooldown));

        var nearbyStockNs = _session.CreateAttachedNetState(out var nearbyStock);
        PlacePlayer(nearbyStock, new Point3D(1502, 1500, 0), Map.Felucca);

        var farNegotiatedNs = _session.CreateAttachedNetState(out var farNegotiated);
        PlacePlayer(farNegotiated, new Point3D(1580, 1500, 0), Map.Felucca);
        Assert.NotNull(ModernProtocolTestHelpers.Negotiate(farNegotiatedNs, ModernClientCaps.Cap_CastBar));

        ModernProtocolTestHelpers.ClearSendBuffer(_session.NetState);
        ModernProtocolTestHelpers.ClearSendBuffer(nearbyNegotiatedNs);
        ModernProtocolTestHelpers.ClearSendBuffer(nearbyNoCapNs);
        ModernProtocolTestHelpers.ClearSendBuffer(nearbyStockNs);
        ModernProtocolTestHelpers.ClearSendBuffer(farNegotiatedNs);

        var recipients = CastAndCooldownSync.BroadcastCastBar(
            _session.Player,
            CastBarState.Start,
            17,
            1500u,
            1500u,
            CastBarFlags.Interruptible
        );

        Assert.Equal(2, recipients);

        var expected = new byte[CastAndCooldownSync.CastBarPacketLength];
        var writer = new SpanWriter(expected);
        CastAndCooldownSync.WriteCastBarFrame(
            ref writer,
            _session.Player.Serial,
            CastBarState.Start,
            17,
            1500u,
            1500u,
            CastBarFlags.Interruptible
        );

        Assert.Equal(expected, ModernProtocolTestHelpers.DrainSentBytes(_session.NetState));
        Assert.Equal(expected, ModernProtocolTestHelpers.DrainSentBytes(nearbyNegotiatedNs));
        Assert.Empty(ModernProtocolTestHelpers.DrainSentBytes(nearbyNoCapNs));
        Assert.Empty(ModernProtocolTestHelpers.DrainSentBytes(nearbyStockNs));
        Assert.Empty(ModernProtocolTestHelpers.DrainSentBytes(farNegotiatedNs));

        // Hidden caster must still notify self, but must NOT leak cast bar to nearby player who cannot see them.
        _session.Player.Hidden = true;
        ModernProtocolTestHelpers.ClearSendBuffer(_session.NetState);
        ModernProtocolTestHelpers.ClearSendBuffer(nearbyNegotiatedNs);

        var hiddenRecipients = CastAndCooldownSync.BroadcastCastBar(
            _session.Player,
            CastBarState.Start,
            17,
            1500u,
            1500u,
            CastBarFlags.Interruptible
        );

        Assert.Equal(1, hiddenRecipients);
        Assert.Equal(expected, ModernProtocolTestHelpers.DrainSentBytes(_session.NetState));
        Assert.Empty(ModernProtocolTestHelpers.DrainSentBytes(nearbyNegotiatedNs));
    }

    [Fact]
    public void SpellLifecycle_StartAndDisturb_EmitsStartThenInterruptWithoutDuplicates()
    {
        var origin = new Point3D(1520, 1520, 0);
        var caster = _session.Player;
        PlacePlayer(caster, origin, Map.Felucca);

        Assert.NotNull(
            ModernProtocolTestHelpers.Negotiate(
                _session.NetState,
                ModernClientCaps.Cap_CastBar | ModernClientCaps.Cap_Cooldown
            )
        );

        var viewerNs = _session.CreateAttachedNetState(out var viewer);
        PlacePlayer(viewer, new Point3D(1524, 1520, 0), Map.Felucca);
        Assert.NotNull(ModernProtocolTestHelpers.Negotiate(viewerNs, ModernClientCaps.Cap_CastBar));

        ModernProtocolTestHelpers.ClearSendBuffer(_session.NetState);
        ModernProtocolTestHelpers.ClearSendBuffer(viewerNs);

        var spell = new TestDeterministicSpell(caster, TimeSpan.FromMilliseconds(2000), TimeSpan.FromMilliseconds(500));
        Assert.True(spell.Cast());

        var selfStartFrames = ExtractModernFrames(
            ModernProtocolTestHelpers.DrainSentBytes(_session.NetState),
            ModernProtocolPackets.OpCastBar
        );
        var viewerStartFrames = ExtractModernFrames(
            ModernProtocolTestHelpers.DrainSentBytes(viewerNs),
            ModernProtocolPackets.OpCastBar
        );

        Assert.Single(selfStartFrames);
        Assert.Single(viewerStartFrames);
        Assert.Equal(selfStartFrames[0], viewerStartFrames[0]);

        var startDecoded = DecodeCastBar(selfStartFrames[0]);
        Assert.Equal(caster.Serial.Value, startDecoded.CasterSerial);
        Assert.Equal(CastBarState.Start, startDecoded.State);
        Assert.Equal(CastAndCooldownSync.UnknownSpellId, startDecoded.SpellId);
        Assert.Equal(2000u, startDecoded.RemainingMs);
        Assert.Equal(2000u, startDecoded.TotalDurationMs);
        Assert.Equal(CastBarFlags.Interruptible, startDecoded.Flags);

        // Disturb mid-cast -> single Interrupt frame with remainingMs=0.
        spell.Disturb(DisturbType.Hurt);

        var selfInterruptFrames = ExtractModernFrames(
            ModernProtocolTestHelpers.DrainSentBytes(_session.NetState),
            ModernProtocolPackets.OpCastBar
        );
        var viewerInterruptFrames = ExtractModernFrames(
            ModernProtocolTestHelpers.DrainSentBytes(viewerNs),
            ModernProtocolPackets.OpCastBar
        );

        Assert.Single(selfInterruptFrames);
        Assert.Single(viewerInterruptFrames);

        var interruptDecoded = DecodeCastBar(selfInterruptFrames[0]);
        Assert.Equal(caster.Serial.Value, interruptDecoded.CasterSerial);
        Assert.Equal(CastBarState.Interrupt, interruptDecoded.State);
        Assert.Equal(0u, interruptDecoded.RemainingMs);
        Assert.Equal(2000u, interruptDecoded.TotalDurationMs);

        // Subsequent FinishSequence must NOT emit a duplicate CastBar frame.
        spell.FinishSequence();
        Assert.Empty(
            ExtractModernFrames(
                ModernProtocolTestHelpers.DrainSentBytes(_session.NetState),
                ModernProtocolPackets.OpCastBar
            )
        );
    }

    [Fact]
    public void SpellLifecycle_StartAndComplete_EmitsFinishAndSpellRecoveryCooldownWithoutDuplicates()
    {
        var origin = new Point3D(1540, 1540, 0);
        var caster = _session.Player;
        PlacePlayer(caster, origin, Map.Felucca);

        Assert.NotNull(
            ModernProtocolTestHelpers.Negotiate(
                _session.NetState,
                ModernClientCaps.Cap_CastBar | ModernClientCaps.Cap_Cooldown
            )
        );

        ModernProtocolTestHelpers.ClearSendBuffer(_session.NetState);

        var spell = new TestDeterministicSpell(caster, TimeSpan.FromMilliseconds(1500), TimeSpan.FromMilliseconds(750));
        Assert.True(spell.Cast());

        var startFrames = ExtractModernFrames(
            ModernProtocolTestHelpers.DrainSentBytes(_session.NetState),
            ModernProtocolPackets.OpCastBar
        );
        Assert.Single(startFrames);
        Assert.Equal(CastBarState.Start, DecodeCastBar(startFrames[0]).State);

        // Complete cast timer -> Finish (0x03) + recovery Cooldown (0x04), and FinishSequence inside OnCast must not duplicate.
        spell.TickCastTimerForTesting();

        var drained = ModernProtocolTestHelpers.DrainSentBytes(_session.NetState);
        var castFrames = ExtractModernFrames(drained, ModernProtocolPackets.OpCastBar);
        var cooldownFrames = ExtractModernFrames(drained, ModernProtocolPackets.OpCooldown);

        Assert.Single(castFrames);
        var finishDecoded = DecodeCastBar(castFrames[0]);
        Assert.Equal(caster.Serial.Value, finishDecoded.CasterSerial);
        Assert.Equal(CastBarState.Finish, finishDecoded.State);
        Assert.Equal(0u, finishDecoded.RemainingMs);
        Assert.Equal(1500u, finishDecoded.TotalDurationMs);

        Assert.Single(cooldownFrames);
        var cdDecoded = DecodeCooldown(cooldownFrames[0]);
        Assert.Equal(CooldownCategory.Spell, cdDecoded.Category);
        Assert.Equal(CastAndCooldownSync.GlobalSpellCooldownId, cdDecoded.ActionId);
        Assert.Equal(750u, cdDecoded.RemainingMs);
        Assert.Equal(750u, cdDecoded.TotalDurationMs);
    }

    [Fact]
    public void RegisteredAndUnregisteredSpellAndMoveIds_AvoidClumsyAndAbilityCollisions()
    {
        var caster = _session.Player;
        PlacePlayer(caster, new Point3D(1550, 1550, 0), Map.Felucca);
        Assert.NotNull(
            ModernProtocolTestHelpers.Negotiate(
                _session.NetState,
                ModernClientCaps.Cap_CastBar | ModernClientCaps.Cap_Cooldown
            )
        );

        // Registered spell (FireballSpell) resolves to SpellRegistry ID 17 (never off-by-one).
        var fireball = new FireballSpell(caster, null);
        Assert.Equal((ushort)17, CastAndCooldownSync.GetSpellRegistryId(fireball));

        ModernProtocolTestHelpers.ClearSendBuffer(_session.NetState);
        Assert.True(fireball.Cast());

        var fireballFrames = ExtractModernFrames(
            ModernProtocolTestHelpers.DrainSentBytes(_session.NetState),
            ModernProtocolPackets.OpCastBar
        );
        Assert.Single(fireballFrames);
        var fireballDecoded = DecodeCastBar(fireballFrames[0]);
        Assert.Equal((ushort)17, fireballDecoded.SpellId);
        Assert.Equal(CastBarState.Start, fireballDecoded.State);
        fireball.FinishSequence();

        // Unregistered spell resolves to UnknownSpellId (0xFFFF), never 0 (ClumsySpell), and SendSpellCooldown skips it.
        var unregisteredSpell = new TestDeterministicSpell(caster, TimeSpan.FromSeconds(1), TimeSpan.Zero);
        Assert.Equal(CastAndCooldownSync.UnknownSpellId, CastAndCooldownSync.GetSpellRegistryId(unregisteredSpell));

        ModernProtocolTestHelpers.ClearSendBuffer(_session.NetState);
        Assert.False(CastAndCooldownSync.SendSpellCooldown(caster, unregisteredSpell, TimeSpan.FromSeconds(1)));
        Assert.Empty(ModernProtocolTestHelpers.DrainSentBytes(_session.NetState));

        // Unregistered SpecialMove resolves to UnknownSpellId (0xFFFF) and SendSpecialMoveCooldown skips it.
        var unregisteredMove = new TestUnregisteredSpecialMove();
        Assert.Equal(CastAndCooldownSync.UnknownSpellId, CastAndCooldownSync.GetSpecialMoveId(unregisteredMove));
        Assert.False(CastAndCooldownSync.SendSpecialMoveCooldown(caster, unregisteredMove, TimeSpan.FromSeconds(3)));
        Assert.Empty(ModernProtocolTestHelpers.DrainSentBytes(_session.NetState));
    }

    [Fact]
    public void CreatureNpcCast_BroadcastsNonInterruptibleCastBarToNearbyNegotiatedPlayer()
    {
        var origin = new Point3D(1560, 1560, 0);
        var viewer = _session.Player;
        PlacePlayer(viewer, new Point3D(1564, 1560, 0), Map.Felucca);
        Assert.NotNull(ModernProtocolTestHelpers.Negotiate(_session.NetState, ModernClientCaps.Cap_CastBar));

        var npc = _session.NewCreature();
        npc.MoveToWorld(origin, Map.Felucca);
        npc.RawStr = 100;
        npc.RawInt = 100;
        npc.Mana = 100;
        npc.Hits = 100;

        ModernProtocolTestHelpers.ClearSendBuffer(_session.NetState);

        var spell = new TestDeterministicSpell(npc, TimeSpan.FromMilliseconds(2250), TimeSpan.Zero);
        Assert.True(spell.Cast());

        var frames = ExtractModernFrames(
            ModernProtocolTestHelpers.DrainSentBytes(_session.NetState),
            ModernProtocolPackets.OpCastBar
        );
        Assert.Single(frames);

        var decoded = DecodeCastBar(frames[0]);
        Assert.Equal(npc.Serial.Value, decoded.CasterSerial);
        Assert.Equal(CastBarState.Start, decoded.State);
        Assert.Equal(2250u, decoded.RemainingMs);
        Assert.Equal(2250u, decoded.TotalDurationMs);
        Assert.Equal(CastBarFlags.None, decoded.Flags);

        spell.FinishSequence();
    }

    [Fact]
    public void WeaponAbilityAndSpecialMove_EmitAbilityCooldownOnlyToNegotiatedClients()
    {
        var player = _session.Player;
        player.RawInt = 100;
        player.Mana = 100;
        Assert.NotNull(ModernProtocolTestHelpers.Negotiate(_session.NetState, ModernClientCaps.Cap_Cooldown));

        var stockNs = _session.CreateAttachedNetState(out var stockPlayer);
        stockPlayer.RawInt = 100;
        stockPlayer.Mana = 100;

        ModernProtocolTestHelpers.ClearSendBuffer(_session.NetState);
        ModernProtocolTestHelpers.ClearSendBuffer(stockNs);

        Assert.True(WeaponAbility.ArmorIgnore.CheckMana(player, true));
        Assert.True(WeaponAbility.ArmorIgnore.CheckMana(stockPlayer, true));

        var abilityBytes = ModernProtocolTestHelpers.DrainSentBytes(_session.NetState);
        Assert.Equal(GoldenAbilityCooldownBytes, abilityBytes);
        Assert.Empty(ExtractModernFrames(ModernProtocolTestHelpers.DrainSentBytes(stockNs), ModernProtocolPackets.OpCooldown));

        // SpecialMove cooldown via SetContext (Bushido HonorableExecution with < 50 skill triggers 3s context timer).
        player.Skills[SkillName.Bushido].Base = 25.0;
        var move = new HonorableExecution();
        var expectedMoveId = (ushort)SpellRegistry.GetRegistryNumber(move);
        ModernProtocolTestHelpers.ClearSendBuffer(_session.NetState);

        move.SetContext(player);

        var moveFrames = ExtractModernFrames(
            ModernProtocolTestHelpers.DrainSentBytes(_session.NetState),
            ModernProtocolPackets.OpCooldown
        );
        Assert.Single(moveFrames);
        var moveCd = DecodeCooldown(moveFrames[0]);
        Assert.Equal(CooldownCategory.Ability, moveCd.Category);
        Assert.Equal(expectedMoveId, moveCd.ActionId);
        Assert.Equal(3000u, moveCd.RemainingMs);
        Assert.Equal(3000u, moveCd.TotalDurationMs);
    }

    [Fact]
    public void BaseHealPotionDrink_EmitsPotionCooldownOnlyToNegotiatedClients()
    {
        var player = _session.Player;
        PlacePlayer(player, new Point3D(1580, 1580, 0), Map.Felucca);
        player.Hits = 50;
        Assert.NotNull(ModernProtocolTestHelpers.Negotiate(_session.NetState, ModernClientCaps.Cap_Cooldown));

        var stockNs = _session.CreateAttachedNetState(out var stockPlayer);
        PlacePlayer(stockPlayer, new Point3D(1582, 1580, 0), Map.Felucca);
        stockPlayer.Hits = 50;

        var potion = _session.TrackItem(new GreaterHealPotion());
        var stockPotion = _session.TrackItem(new GreaterHealPotion());

        ModernProtocolTestHelpers.ClearSendBuffer(_session.NetState);
        ModernProtocolTestHelpers.ClearSendBuffer(stockNs);

        potion.Drink(player);
        stockPotion.Drink(stockPlayer);

        var modernFrames = ExtractModernFrames(
            ModernProtocolTestHelpers.DrainSentBytes(_session.NetState),
            ModernProtocolPackets.OpCooldown
        );
        Assert.Single(modernFrames);
        Assert.Equal(GoldenPotionCooldownBytes, modernFrames[0]);

        var stockFrames = ExtractModernFrames(
            ModernProtocolTestHelpers.DrainSentBytes(stockNs),
            ModernProtocolPackets.OpCooldown
        );
        Assert.Empty(stockFrames);
    }

    private static void PlacePlayer(PlayerMobile player, Point3D location, Map map)
    {
        var ns = player.NetState;
        player.NetState = null;
        player.Player = true;
        player.MoveToWorld(location, map);
        player.RawStr = 100;
        player.RawDex = 100;
        player.RawInt = 100;
        player.Hits = 100;
        player.Mana = 100;
        player.NetState = ns;
    }

    private static List<byte[]> ExtractModernFrames(ReadOnlySpan<byte> stream, byte expectedOp)
    {
        var results = new List<byte[]>();
        for (var i = 0; i + ModernProtocolPackets.EnvelopeHeaderSize <= stream.Length; i++)
        {
            if (stream[i] != ModernProtocolPackets.PacketId || stream[i + 3] != ModernProtocolPackets.SubcommandId)
            {
                continue;
            }

            var len = (stream[i + 1] << 8) | stream[i + 2];
            if (len < ModernProtocolPackets.EnvelopeHeaderSize || i + len > stream.Length)
            {
                continue;
            }

            if (stream[i + 4] == expectedOp)
            {
                results.Add(stream.Slice(i, len).ToArray());
                i += len - 1;
            }
        }

        return results;
    }

    private static DecodedCastBar DecodeCastBar(ReadOnlySpan<byte> frame)
    {
        Assert.Equal(CastAndCooldownSync.CastBarPacketLength, frame.Length);
        var reader = new SpanReader(frame.Slice(ModernProtocolPackets.EnvelopeHeaderSize));
        var casterSerial = reader.ReadUInt32();
        var state = (CastBarState)reader.ReadByte();
        var spellId = reader.ReadUInt16();
        var remainingMs = reader.ReadUInt32();
        var totalDurationMs = reader.ReadUInt32();
        var flags = (CastBarFlags)reader.ReadByte();
        return new DecodedCastBar(casterSerial, state, spellId, remainingMs, totalDurationMs, flags);
    }

    private static DecodedCooldown DecodeCooldown(ReadOnlySpan<byte> frame)
    {
        Assert.Equal(CastAndCooldownSync.CooldownPacketLength, frame.Length);
        var reader = new SpanReader(frame.Slice(ModernProtocolPackets.EnvelopeHeaderSize));
        var category = (CooldownCategory)reader.ReadByte();
        var actionId = reader.ReadUInt16();
        var remainingMs = reader.ReadUInt32();
        var totalDurationMs = reader.ReadUInt32();
        return new DecodedCooldown(category, actionId, remainingMs, totalDurationMs);
    }

    private readonly record struct DecodedCastBar(
        uint CasterSerial,
        CastBarState State,
        ushort SpellId,
        uint RemainingMs,
        uint TotalDurationMs,
        CastBarFlags Flags
    );

    private readonly record struct DecodedCooldown(
        CooldownCategory Category,
        ushort ActionId,
        uint RemainingMs,
        uint TotalDurationMs
    );

    private sealed class TestDeterministicSpell : Spell
    {
        private static readonly SpellInfo TestInfo = new(
            "Test Cast",
            "In Test",
            212,
            9041
        );

        private readonly TimeSpan _castDelay;
        private readonly TimeSpan _recovery;

        public TestDeterministicSpell(Mobile caster, TimeSpan castDelay, TimeSpan recovery)
            : base(caster, null, TestInfo)
        {
            _castDelay = castDelay;
            _recovery = recovery;
        }

        public override TimeSpan CastDelayBase => _castDelay;

        public override bool ClearHandsOnCast => false;

        public override bool ShowHandMovement => false;

        public override bool RevealOnCast => false;

        public override int GetMana() => 0;

        public override TimeSpan GetCastDelay() => _castDelay;

        public override TimeSpan GetCastRecovery() => _recovery;

        public override TimeSpan GetDisturbRecovery() => TimeSpan.Zero;

        public override void OnCast()
        {
            FinishSequence();
        }
    }

    private sealed class TestUnregisteredSpecialMove : SpecialMove
    {
    }
}
