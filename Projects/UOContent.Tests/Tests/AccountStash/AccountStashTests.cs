using System;
using System.Buffers;
using System.Collections.Generic;
using System.Text;
using Server.Engines.AccountStash;
using Server.Engines.ModernProtocol;
using Server.Items;
using Server.Mobiles;
using Server.Network;
using Xunit;

namespace Server.Tests.AccountStash;

[Collection("Sequential UOContent Tests")]
public sealed class AccountStashTests
{
    private sealed class RestrictedSecureContainer : BaseContainer
    {
        public RestrictedSecureContainer() : base(0x0E43) => IsSecure = true;

        public override bool IsAccessibleTo(Mobile m) => false;
    }
    private readonly record struct ParsedStashTab(
        byte TabIndex,
        uint ContainerSerial,
        ushort IconId,
        ushort Hue,
        string Name
    );

    private readonly record struct ParsedStashSnapshot(
        uint BankBoxSerial,
        List<ParsedStashTab> Tabs
    );

    private readonly record struct ParsedTooltipSnapshot(
        uint ItemSerial,
        uint RevisionSeq,
        uint OplHash,
        TooltipSlotKind SlotKind,
        TooltipRarity Rarity,
        List<TooltipStatEntry> Stats,
        int FrameLength
    );

    [Fact]
    public void BankTabMetadata_SaveReload_RoundTripsAndPrunesDeletedBags()
    {
        using var scope = ModernProtocolRouter.PushTestIsolationScope();
        using var session = new ModernProtocolTestSession();
        BankTabMetadata.ClearAllForTesting();

        var player = session.Player;
        var bank = player.BankBox;
        bank.Open();

        var bag1 = session.TrackItem(new BankTabBag(player, "Gear", 0x0481));
        var bag2 = session.TrackItem(new BankTabBag(player, "Reagents", 0x0044));
        var bag3 = session.TrackItem(new BankTabBag(player, "Orphan", 0));

        bank.DropItem(bag1);
        bank.DropItem(bag2);
        bank.DropItem(bag3);

        Assert.True(BankTabMetadata.TryAddTab(player, bag1, "Gear", 0x0E76, 0x0481, out _));
        Assert.True(BankTabMetadata.TryAddTab(player, bag2, "Reagents", 0x0E75, 0x0044, out _));
        Assert.True(BankTabMetadata.TryAddTab(player, bag3, "Orphan", 0x0E76, 0, out _));

        // Verify BankTabBag item drop uses canonical stock Container.TryDropItem.
        var sword = session.TrackItem(new Longsword());
        Assert.True(bag1.TryDropItem(player, sword, false));
        Assert.Equal(bag1, sword.Parent);

        var persistence = new BankTabMetadata();
        try
        {
            var writer = new BufferWriter(true);
            persistence.Serialize(writer);

            // Delete bag3 before reload to prove orphaned serials prune safely on Deserialize.
            bag3.Delete();
            BankTabMetadata.ClearAllForTesting();
            Assert.Empty(BankTabMetadata.GetValidTabs(player));

            var reader = new BufferReader(writer.Buffer.AsSpan(0, (int)writer.Position).ToArray());
            persistence.Deserialize(reader);
            Assert.Equal(writer.Position, reader.Position);

            var restored = BankTabMetadata.GetValidTabs(player);
            Assert.Equal(2, restored.Count);
            Assert.Equal(bag1.Serial, restored[0].BagSerial);
            Assert.Equal("Gear", restored[0].TabName);
            Assert.Equal((ushort)0x0E76, restored[0].IconGraphic);
            Assert.Equal((ushort)0x0481, restored[0].Hue);
            Assert.Equal(0, restored[0].SortOrder);

            Assert.Equal(bag2.Serial, restored[1].BagSerial);
            Assert.Equal("Reagents", restored[1].TabName);
            Assert.Equal((ushort)0x0E75, restored[1].IconGraphic);
            Assert.Equal((ushort)0x0044, restored[1].Hue);
            Assert.Equal(1, restored[1].SortOrder);

            Assert.Equal(bag1, sword.Parent);
        }
        finally
        {
            persistence.Unregister();
            BankTabMetadata.ClearAllForTesting();
        }
    }

    [Fact]
    public void StashTabSync_CreateRenameDelete_HappyPathsAndGoldenWireLayout()
    {
        using var scope = ModernProtocolRouter.PushTestIsolationScope();
        using var session = new ModernProtocolTestSession();
        BankTabMetadata.ClearAllForTesting();
        StashTabSyncHandler.RegisterHandlers();

        long nowTick = 10_000;
        ModernProtocolRouter.TickProvider = () => nowTick;

        var player = session.Player;
        var bank = player.BankBox;
        bank.Open();

        ModernProtocolTestHelpers.Negotiate(session.NetState, ModernClientCaps.Cap_StashTabs);

        // 1) CreateTab ("Weapons", icon=0x0E76, hue=0x0026)
        var createPayload = BuildCreateTabPayload(0x0E76, 0x0026, "Weapons");
        ModernProtocolTestHelpers.DispatchBody(session.NetState, ModernProtocolPackets.OpStashTabSync, createPayload);

        var createdFrame = FindLastModernFrame(session.DrainSentBytes(), ModernProtocolPackets.OpStashTabSync);
        Assert.NotNull(createdFrame);

        var snap1 = ParseStashSnapshot(createdFrame);
        Assert.Equal(bank.Serial.Value, snap1.BankBoxSerial);
        Assert.Single(snap1.Tabs);
        Assert.Equal(0, snap1.Tabs[0].TabIndex);
        Assert.Equal("Weapons", snap1.Tabs[0].Name);
        Assert.Equal((ushort)0x0E76, snap1.Tabs[0].IconId);
        Assert.Equal((ushort)0x0026, snap1.Tabs[0].Hue);

        var bag = World.FindItem((Serial)snap1.Tabs[0].ContainerSerial) as BankTabBag;
        Assert.NotNull(bag);
        session.TrackItem(bag);
        Assert.Equal(bank, bag.Parent);
        Assert.Equal("Weapons", bag.Name);

        // Golden wire byte verification for exact 0x02 Snapshot envelope + payload:
        // [0xF0][u16 len][0xB0][0x07][0x02][u32 bankSerial][0x01][0x00][u32 bagSerial][0x0E 0x76][0x00 0x26][0x07]["Weapons"]
        var expectedLen = 5 + 6 + 10 + 7; // 28 bytes
        Assert.Equal(expectedLen, createdFrame.Length);
        Assert.Equal(0xF0, createdFrame[0]);
        Assert.Equal(0x00, createdFrame[1]);
        Assert.Equal(28, createdFrame[2]);
        Assert.Equal(0xB0, createdFrame[3]);
        Assert.Equal(0x07, createdFrame[4]);
        Assert.Equal(0x02, createdFrame[5]);

        // 2) UpdateTab / RenameTab with control chars stripped
        nowTick += 1000;
        var updatePayload = BuildUpdateTabPayload(0, 0x0E75, 0x0489, "\u0001Armory\u007F");
        ModernProtocolTestHelpers.DispatchBody(session.NetState, ModernProtocolPackets.OpStashTabSync, updatePayload);

        var updatedFrame = FindLastModernFrame(session.DrainSentBytes(), ModernProtocolPackets.OpStashTabSync);
        Assert.NotNull(updatedFrame);
        var snap2 = ParseStashSnapshot(updatedFrame);
        Assert.Single(snap2.Tabs);
        Assert.Equal("Armory", snap2.Tabs[0].Name);
        Assert.Equal((ushort)0x0E75, snap2.Tabs[0].IconId);
        Assert.Equal((ushort)0x0489, snap2.Tabs[0].Hue);
        Assert.Equal("Armory", bag.Name);
        Assert.Equal(0x0489, bag.Hue);
        // BankTabBag.ItemID stays pinned to DefaultIconGraphic regardless of client-supplied iconId.
        Assert.Equal((int)BankTabMetadata.DefaultIconGraphic, bag.ItemID);

        // 3) RequestSnapshot returns identical authoritative snapshot
        nowTick += 1000;
        ModernProtocolTestHelpers.DispatchBody(
            session.NetState,
            ModernProtocolPackets.OpStashTabSync,
            new[] { StashTabSyncHandler.SubOpRequestSnapshot }
        );
        var reqFrame = FindLastModernFrame(session.DrainSentBytes(), ModernProtocolPackets.OpStashTabSync);
        Assert.NotNull(reqFrame);
        var snap3 = ParseStashSnapshot(reqFrame);
        Assert.Single(snap3.Tabs);
        Assert.Equal("Armory", snap3.Tabs[0].Name);

        // 4) DeleteTab on empty bag succeeds and deletes bag
        nowTick += 1000;
        ModernProtocolTestHelpers.DispatchBody(
            session.NetState,
            ModernProtocolPackets.OpStashTabSync,
            new byte[] { StashTabSyncHandler.SubOpDeleteTab, 0 }
        );
        var deletedFrame = FindLastModernFrame(session.DrainSentBytes(), ModernProtocolPackets.OpStashTabSync);
        Assert.NotNull(deletedFrame);
        var snap4 = ParseStashSnapshot(deletedFrame);
        Assert.Empty(snap4.Tabs);
        Assert.True(bag.Deleted);

        BankTabMetadata.ClearAllForTesting();
    }

    [Fact]
    public void StashTabSync_RejectsClosedBankCapBankFullAndNonEmptyDeleteWithSnapshotResync()
    {
        using var scope = ModernProtocolRouter.PushTestIsolationScope();
        using var session = new ModernProtocolTestSession();
        BankTabMetadata.ClearAllForTesting();
        StashTabSyncHandler.RegisterHandlers();

        long nowTick = 20_000;
        ModernProtocolRouter.TickProvider = () => nowTick;

        var player = session.Player;
        var bank = player.BankBox;
        bank.Close();

        ModernProtocolTestHelpers.Negotiate(session.NetState, ModernClientCaps.Cap_StashTabs);

        // A) Closed bank rejects CreateTab and pushes 0x02 Snapshot resync + player feedback
        ModernProtocolTestHelpers.DispatchBody(
            session.NetState,
            ModernProtocolPackets.OpStashTabSync,
            BuildCreateTabPayload(0x0E76, 0, "Blocked")
        );
        var closedBytes = session.DrainSentBytes();
        var closedSnap = FindLastModernFrame(closedBytes, ModernProtocolPackets.OpStashTabSync);
        Assert.NotNull(closedSnap);
        Assert.Empty(ParseStashSnapshot(closedSnap).Tabs);
        Assert.Empty(BankTabMetadata.GetValidTabs(player));
        Assert.True(closedBytes.Length > closedSnap.Length); // Feedback message + snapshot emitted

        // Open bank and create 1 tab with an item inside
        bank.Open();
        nowTick += 2000;
        ModernProtocolTestHelpers.DispatchBody(
            session.NetState,
            ModernProtocolPackets.OpStashTabSync,
            BuildCreateTabPayload(0x0E76, 0, "Loot")
        );
        var snapCreated = ParseStashSnapshot(
            FindLastModernFrame(session.DrainSentBytes(), ModernProtocolPackets.OpStashTabSync)
        );
        var lootBag = (BankTabBag)World.FindItem((Serial)snapCreated.Tabs[0].ContainerSerial);
        session.TrackItem(lootBag);

        var dagger = session.TrackItem(new Dagger());
        Assert.True(lootBag.TryDropItem(player, dagger, false));

        // B) Non-empty DeleteTab MUST reject, preserve bag + item, and push 0x02 Snapshot resync
        nowTick += 2000;
        ModernProtocolTestHelpers.DispatchBody(
            session.NetState,
            ModernProtocolPackets.OpStashTabSync,
            new byte[] { StashTabSyncHandler.SubOpDeleteTab, 0 }
        );
        var nonEmptyBytes = session.DrainSentBytes();
        var nonEmptySnapFrame = FindLastModernFrame(nonEmptyBytes, ModernProtocolPackets.OpStashTabSync);
        Assert.NotNull(nonEmptySnapFrame);
        var nonEmptySnap = ParseStashSnapshot(nonEmptySnapFrame);
        Assert.Single(nonEmptySnap.Tabs);
        Assert.False(lootBag.Deleted);
        Assert.Equal(lootBag, dagger.Parent);
        Assert.True(nonEmptyBytes.Length > nonEmptySnapFrame.Length);

        // C) BankBox at capacity rejects CreateTab with resync and leaks zero bags
        var originalMaxItems = bank.MaxItems;
        bank.MaxItems = bank.TotalItems;
        nowTick += 2000;
        ModernProtocolTestHelpers.DispatchBody(
            session.NetState,
            ModernProtocolPackets.OpStashTabSync,
            BuildCreateTabPayload(0x0E76, 0, "FullBank")
        );
        var fullBytes = session.DrainSentBytes();
        var fullSnapFrame = FindLastModernFrame(fullBytes, ModernProtocolPackets.OpStashTabSync);
        Assert.NotNull(fullSnapFrame);
        Assert.Single(ParseStashSnapshot(fullSnapFrame).Tabs);
        Assert.Single(BankTabMetadata.GetValidTabs(player));
        bank.MaxItems = originalMaxItems;

        // D) 16-tab cap rejects 17th CreateTab with resync
        for (var i = 1; i < BankTabMetadata.MaxTabsPerPlayer; i++)
        {
            nowTick += 1000;
            ModernProtocolTestHelpers.DispatchBody(
                session.NetState,
                ModernProtocolPackets.OpStashTabSync,
                BuildCreateTabPayload(0x0E76, 0, $"Tab {i + 1}")
            );
            var frame = FindLastModernFrame(session.DrainSentBytes(), ModernProtocolPackets.OpStashTabSync);
            Assert.NotNull(frame);
            var parsed = ParseStashSnapshot(frame);
            var newestBag = World.FindItem((Serial)parsed.Tabs[^1].ContainerSerial);
            if (newestBag != null)
            {
                session.TrackItem(newestBag);
            }
        }

        Assert.Equal(BankTabMetadata.MaxTabsPerPlayer, BankTabMetadata.GetValidTabs(player).Count);

        nowTick += 1000;
        ModernProtocolTestHelpers.DispatchBody(
            session.NetState,
            ModernProtocolPackets.OpStashTabSync,
            BuildCreateTabPayload(0x0E76, 0, "Tab 17")
        );
        var capBytes = session.DrainSentBytes();
        var capSnapFrame = FindLastModernFrame(capBytes, ModernProtocolPackets.OpStashTabSync);
        Assert.NotNull(capSnapFrame);
        Assert.Equal(BankTabMetadata.MaxTabsPerPlayer, ParseStashSnapshot(capSnapFrame).Tabs.Count);
        Assert.True(capBytes.Length > capSnapFrame.Length);

        BankTabMetadata.ClearAllForTesting();
    }

    [Fact]
    public void StructuredTooltip_EncodesLosslesslyTruncatesAt512BAndTracksRevisionSeq()
    {
        using var scope = ModernProtocolRouter.PushTestIsolationScope();
        using var session = new ModernProtocolTestSession();
        StructuredTooltipHandler.RegisterHandlers();

        long nowTick = 30_000;
        ModernProtocolRouter.TickProvider = () => nowTick;

        var player = session.Player;
        if (player.Backpack == null)
        {
            player.AddItem(session.TrackItem(new Backpack()));
        }

        var prevNs = player.NetState;
        player.NetState = null;
        player.MoveToWorld(new Point3D(1000, 1000, 0), Map.Felucca);
        player.NetState = prevNs;

        ModernProtocolTestHelpers.Negotiate(session.NetState, ModernClientCaps.Cap_StructuredTooltip);

        // 1) Verify OL_ROBE = 18 and Spellbook = Utility (even though Spellbook uses Layer.OneHanded)
        var robe = session.TrackItem(new Robe());
        Assert.Equal(TooltipSlotKind.Robe, StructuredTooltipHandler.ClassifySlotKind(robe));
        var spellbook = session.TrackItem(new Spellbook());
        Assert.Equal(TooltipSlotKind.Utility, StructuredTooltipHandler.ClassifySlotKind(spellbook));

        // 2) Verify >15-affix weapon encodes losslessly within 512 B with exact ADR-002 stat IDs
        var blade = session.TrackItem(new Katana());
        player.Backpack.DropItem(blade);
        blade.Attributes.WeaponDamage = 45;
        blade.Attributes.WeaponSpeed = 30;
        blade.Attributes.AttackChance = 15;
        blade.Attributes.DefendChance = 12;
        blade.Attributes.Luck = 100;
        blade.Attributes.SpellChanneling = 1;
        blade.Attributes.BonusStr = 8;
        blade.Attributes.BonusDex = 7;
        blade.Attributes.BonusInt = 6;
        blade.Attributes.RegenHits = 2;
        blade.Attributes.RegenStam = 3;
        blade.Attributes.RegenMana = 4;
        blade.Attributes.LowerManaCost = 8;
        blade.WeaponAttributes.HitLeechHits = 40;
        blade.WeaponAttributes.HitLeechMana = 35;
        blade.WeaponAttributes.HitLightning = 50;
        blade.WeaponAttributes.HitLowerDefend = 30;
        blade.WeaponAttributes.SelfRepair = 5;
        blade.Slayer = SlayerName.Silver;
        blade.SkillBonuses.SetValues(0, SkillName.Swords, 10.5);

        ModernProtocolTestHelpers.DispatchBody(
            session.NetState,
            ModernProtocolPackets.OpStructuredItemTooltip,
            BuildTooltipRequestPayload(blade.Serial.Value)
        );
        var frame1 = FindLastModernFrame(session.DrainSentBytes(), ModernProtocolPackets.OpStructuredItemTooltip);
        Assert.NotNull(frame1);
        Assert.True(frame1.Length <= StructuredTooltipHandler.MaxFrameBytes);

        var snap1 = ParseTooltipSnapshot(frame1);
        Assert.Equal(blade.Serial.Value, snap1.ItemSerial);
        Assert.Equal(1u, snap1.RevisionSeq);
        Assert.Equal(TooltipSlotKind.OneHandedWeapon, snap1.SlotKind);
        Assert.Equal(MagicItemRarity.LegendaryArtifact, ItemRarity.GetRarity(blade));
        Assert.Equal(TooltipRarity.Legendary, snap1.Rarity);
        Assert.True(snap1.Stats.Count >= 20);
        Assert.Contains(snap1.Stats, s => s.StatId == TooltipStatId.WeaponDamage && s.Value == 45);
        Assert.Contains(snap1.Stats, s => s.StatId == TooltipStatId.HitLightning && s.Value == 50);
        Assert.Contains(
            snap1.Stats,
            s => s.StatId == StructuredTooltipHandler.SkillBonusStatId(SkillName.Swords) && s.Value == 105
        );

        // 3) Mutate item stat -> revisionSeq increments monotonically; unchanged re-request preserves revisionSeq
        nowTick += 200;
        ModernProtocolTestHelpers.DispatchBody(
            session.NetState,
            ModernProtocolPackets.OpStructuredItemTooltip,
            BuildTooltipRequestPayload(blade.Serial.Value)
        );
        var snapSame = ParseTooltipSnapshot(
            FindLastModernFrame(session.DrainSentBytes(), ModernProtocolPackets.OpStructuredItemTooltip)
        );
        Assert.Equal(1u, snapSame.RevisionSeq);

        blade.Attributes.Luck = 150;
        nowTick += 200;
        ModernProtocolTestHelpers.DispatchBody(
            session.NetState,
            ModernProtocolPackets.OpStructuredItemTooltip,
            BuildTooltipRequestPayload(blade.Serial.Value)
        );
        var snapMutated = ParseTooltipSnapshot(
            FindLastModernFrame(session.DrainSentBytes(), ModernProtocolPackets.OpStructuredItemTooltip)
        );
        Assert.Equal(2u, snapMutated.RevisionSeq);

        // Explicit BumpRevision increments even when oplHash and stats are unchanged
        StructuredTooltipHandler.BumpRevision(blade);
        nowTick += 200;
        ModernProtocolTestHelpers.DispatchBody(
            session.NetState,
            ModernProtocolPackets.OpStructuredItemTooltip,
            BuildTooltipRequestPayload(blade.Serial.Value)
        );
        var snapBumped = ParseTooltipSnapshot(
            FindLastModernFrame(session.DrainSentBytes(), ModernProtocolPackets.OpStructuredItemTooltip)
        );
        Assert.Equal(3u, snapBumped.RevisionSeq);

        // 4) Maximally stuffed weapon (> 55 stats) deterministically truncates to <= 512 B (<= 49 stats <= 64)
        var mega = session.TrackItem(new Katana());
        player.Backpack.DropItem(mega);
        mega.AosElementDamages.Physical = 20;
        mega.AosElementDamages.Fire = 20;
        mega.AosElementDamages.Cold = 20;
        mega.AosElementDamages.Poison = 20;
        mega.AosElementDamages.Energy = 20;
        mega.WeaponAttributes.ResistPhysicalBonus = 10;
        mega.WeaponAttributes.ResistFireBonus = 10;
        mega.WeaponAttributes.ResistColdBonus = 10;
        mega.WeaponAttributes.ResistPoisonBonus = 10;
        mega.WeaponAttributes.ResistEnergyBonus = 10;
        mega.Attributes.RegenHits = 2;
        mega.Attributes.RegenStam = 2;
        mega.Attributes.RegenMana = 2;
        mega.Attributes.DefendChance = 15;
        mega.Attributes.AttackChance = 15;
        mega.Attributes.BonusStr = 5;
        mega.Attributes.BonusDex = 5;
        mega.Attributes.BonusInt = 5;
        mega.Attributes.BonusHits = 5;
        mega.Attributes.BonusStam = 5;
        mega.Attributes.BonusMana = 5;
        mega.Attributes.WeaponDamage = 50;
        mega.Attributes.WeaponSpeed = 30;
        mega.Attributes.SpellDamage = 12;
        mega.Attributes.CastRecovery = 2;
        mega.Attributes.CastSpeed = 1;
        mega.Attributes.LowerManaCost = 8;
        mega.Attributes.LowerRegCost = 15;
        mega.Attributes.ReflectPhysical = 10;
        mega.Attributes.EnhancePotions = 15;
        mega.Attributes.Luck = 100;
        mega.Attributes.SpellChanneling = 1;
        mega.Attributes.NightSight = 1;
        mega.Attributes.IncreasedKarmaLoss = 5;
        mega.WeaponAttributes.LowerStatReq = 20;
        mega.WeaponAttributes.SelfRepair = 5;
        mega.WeaponAttributes.HitLeechHits = 40;
        mega.WeaponAttributes.HitLeechStam = 40;
        mega.WeaponAttributes.HitLeechMana = 40;
        mega.WeaponAttributes.HitLowerAttack = 30;
        mega.WeaponAttributes.HitLowerDefend = 30;
        mega.WeaponAttributes.HitMagicArrow = 30;
        mega.WeaponAttributes.HitHarm = 30;
        mega.WeaponAttributes.HitFireball = 30;
        mega.WeaponAttributes.HitLightning = 30;
        mega.WeaponAttributes.HitDispel = 30;
        mega.WeaponAttributes.HitColdArea = 30;
        mega.WeaponAttributes.HitFireArea = 30;
        mega.WeaponAttributes.HitPoisonArea = 30;
        mega.WeaponAttributes.HitEnergyArea = 30;
        mega.WeaponAttributes.HitPhysicalArea = 30;
        mega.WeaponAttributes.UseBestSkill = 1;
        mega.WeaponAttributes.MageWeapon = 25;
        mega.WeaponAttributes.DurabilityBonus = 50;
        mega.Slayer = SlayerName.Silver;
        mega.Slayer2 = SlayerName.DragonSlaying;
        mega.SkillBonuses.SetValues(0, SkillName.Swords, 10.0);
        mega.SkillBonuses.SetValues(1, SkillName.Tactics, 10.0);

        nowTick += 1000;
        ModernProtocolTestHelpers.DispatchBody(
            session.NetState,
            ModernProtocolPackets.OpStructuredItemTooltip,
            BuildTooltipRequestPayload(mega.Serial.Value)
        );
        var megaFrame = FindLastModernFrame(session.DrainSentBytes(), ModernProtocolPackets.OpStructuredItemTooltip);
        Assert.NotNull(megaFrame);
        Assert.True(megaFrame.Length <= StructuredTooltipHandler.MaxFrameBytes);

        var megaSnap = ParseTooltipSnapshot(megaFrame);
        Assert.Equal(StructuredTooltipHandler.MaxEncodedStats, megaSnap.Stats.Count);
        Assert.True(megaSnap.Stats.Count <= StructuredTooltipHandler.MaxProtocolStats);
        // Priority truncation keeps Tier 1 (WeaponDamageRange) and Tier 2 (PhysicalResist) at the front
        Assert.Equal(TooltipStatId.WeaponDamageRange, megaSnap.Stats[0].StatId);
        Assert.Contains(megaSnap.Stats, s => s.StatId == TooltipStatId.PhysicalResist && s.Value == 10);
        Assert.Contains(megaSnap.Stats, s => s.StatId == TooltipStatId.WeaponDamage && s.Value == 50);
    }

    [Fact]
    public void StructuredTooltip_EnforcesCanSeeOwnershipAndRateLimit()
    {
        using var scope = ModernProtocolRouter.PushTestIsolationScope();
        using var session = new ModernProtocolTestSession();
        StructuredTooltipHandler.RegisterHandlers();

        long nowTick = 40_000;
        ModernProtocolRouter.TickProvider = () => nowTick;

        var player = session.Player;
        if (player.Backpack == null)
        {
            player.AddItem(session.TrackItem(new Backpack()));
        }

        var testMap = player.Map != null && player.Map != Map.Internal ? player.Map : Map.Felucca;
        var prevNs = player.NetState;
        player.NetState = null;
        player.MoveToWorld(new Point3D(1000, 1000, 0), testMap);
        player.NetState = prevNs;

        var otherPlayer = session.NewPlayer();
        if (otherPlayer.Backpack == null)
        {
            otherPlayer.AddItem(session.TrackItem(new Backpack()));
        }

        otherPlayer.MoveToWorld(new Point3D(1001, 1000, 0), testMap);

        ModernProtocolTestHelpers.Negotiate(session.NetState, ModernClientCaps.Cap_StructuredTooltip);

        // 1) Hidden ground item -> denied
        var hiddenItem = session.TrackItem(new Longsword { Visible = false });
        hiddenItem.MoveToWorld(new Point3D(1001, 1000, 0), testMap);
        session.ClearSendBuffer();
        ModernProtocolTestHelpers.DispatchBody(
            session.NetState,
            ModernProtocolPackets.OpStructuredItemTooltip,
            BuildTooltipRequestPayload(hiddenItem.Serial.Value)
        );
        Assert.Empty(session.DrainSentBytes());

        // 2) Another player's private backpack item -> denied
        var otherSecret = session.TrackItem(new Katana());
        otherPlayer.Backpack.DropItem(otherSecret);
        session.ClearSendBuffer();
        ModernProtocolTestHelpers.DispatchBody(
            session.NetState,
            ModernProtocolPackets.OpStructuredItemTooltip,
            BuildTooltipRequestPayload(otherSecret.Serial.Value)
        );
        Assert.Empty(session.DrainSentBytes());

        // 3) Closed own BankBox item -> denied until BankBox.Open()
        var bankedItem = session.TrackItem(new VikingSword());
        player.BankBox.DropItem(bankedItem);
        player.BankBox.Close();
        session.ClearSendBuffer();
        ModernProtocolTestHelpers.DispatchBody(
            session.NetState,
            ModernProtocolPackets.OpStructuredItemTooltip,
            BuildTooltipRequestPayload(bankedItem.Serial.Value)
        );
        Assert.Empty(session.DrainSentBytes());

        // 4) Out-of-range ground item -> denied
        var farItem = session.TrackItem(new Broadsword());
        farItem.MoveToWorld(new Point3D(1200, 1200, 0), testMap);
        session.ClearSendBuffer();
        ModernProtocolTestHelpers.DispatchBody(
            session.NetState,
            ModernProtocolPackets.OpStructuredItemTooltip,
            BuildTooltipRequestPayload(farItem.Serial.Value)
        );
        Assert.Empty(session.DrainSentBytes());

        // 4b) Closed world container item -> denied until opened by player; secure chest -> denied
        var worldChest = session.TrackItem(new WoodenChest());
        worldChest.MoveToWorld(new Point3D(1001, 1000, 0), testMap);
        var chestLoot = session.TrackItem(new VikingSword());
        worldChest.DropItem(chestLoot);
        session.ClearSendBuffer();
        ModernProtocolTestHelpers.DispatchBody(
            session.NetState,
            ModernProtocolPackets.OpStructuredItemTooltip,
            BuildTooltipRequestPayload(chestLoot.Serial.Value)
        );
        Assert.Empty(session.DrainSentBytes());

        // Once opened by the player, inspection succeeds
        worldChest.ProcessOpeners(player);
        session.ClearSendBuffer();
        ModernProtocolTestHelpers.DispatchBody(
            session.NetState,
            ModernProtocolPackets.OpStructuredItemTooltip,
            BuildTooltipRequestPayload(chestLoot.Serial.Value)
        );
        Assert.NotNull(FindLastModernFrame(session.DrainSentBytes(), ModernProtocolPackets.OpStructuredItemTooltip));

        // Secure container not accessible to player -> denied even if listed in Openers
        var prevSecureFlag = Item.SecureFlag;
        if (Item.SecureFlag == 0)
        {
            Item.SecureFlag = 0x02;
        }

        try
        {
            var secureChest = session.TrackItem(new RestrictedSecureContainer());
            secureChest.MoveToWorld(new Point3D(1001, 1000, 0), testMap);
            secureChest.IsSecure = true;
            Assert.True(secureChest.IsSecure);
            var secureLoot = session.TrackItem(new Broadsword());
            secureChest.DropItem(secureLoot);
            secureChest.ProcessOpeners(player);
            session.ClearSendBuffer();
            ModernProtocolTestHelpers.DispatchBody(
                session.NetState,
                ModernProtocolPackets.OpStructuredItemTooltip,
                BuildTooltipRequestPayload(secureLoot.Serial.Value)
            );
            Assert.Empty(session.DrainSentBytes());
        }
        finally
        {
            Item.SecureFlag = prevSecureFlag;
        }

        // 5) Rate limit (<= 10/s, burst 10): after advancing ticks, 10 requests succeed and 11th is throttled
        var ownItem = session.TrackItem(new Dagger());
        player.Backpack.DropItem(ownItem);
        session.ClearSendBuffer();
        nowTick += 5000;

        for (var i = 0; i < ModernProtocolRouter.TooltipBurst; i++)
        {
            ModernProtocolTestHelpers.DispatchBody(
                session.NetState,
                ModernProtocolPackets.OpStructuredItemTooltip,
                BuildTooltipRequestPayload(ownItem.Serial.Value)
            );
            var okFrame = FindLastModernFrame(session.DrainSentBytes(), ModernProtocolPackets.OpStructuredItemTooltip);
            Assert.NotNull(okFrame);
        }

        // 11th request in same tick -> throttled (0 bytes)
        ModernProtocolTestHelpers.DispatchBody(
            session.NetState,
            ModernProtocolPackets.OpStructuredItemTooltip,
            BuildTooltipRequestPayload(ownItem.Serial.Value)
        );
        Assert.Empty(session.DrainSentBytes());

        // Advance 200 ms (> 100 ms per token at 10/s) -> allowed again
        nowTick += 200;
        ModernProtocolTestHelpers.DispatchBody(
            session.NetState,
            ModernProtocolPackets.OpStructuredItemTooltip,
            BuildTooltipRequestPayload(ownItem.Serial.Value)
        );
        Assert.NotNull(FindLastModernFrame(session.DrainSentBytes(), ModernProtocolPackets.OpStructuredItemTooltip));
    }

    private static byte[] BuildCreateTabPayload(ushort iconId, ushort hue, string name)
    {
        var nameBytes = Encoding.UTF8.GetBytes(name);
        var buf = new byte[6 + nameBytes.Length];
        var writer = new SpanWriter(buf);
        writer.Write(StashTabSyncHandler.SubOpCreateTab);
        writer.Write(iconId);
        writer.Write(hue);
        writer.Write((byte)nameBytes.Length);
        writer.Write(nameBytes);
        return buf;
    }

    private static byte[] BuildUpdateTabPayload(byte tabIndex, ushort iconId, ushort hue, string name)
    {
        var nameBytes = Encoding.UTF8.GetBytes(name);
        var buf = new byte[7 + nameBytes.Length];
        var writer = new SpanWriter(buf);
        writer.Write(StashTabSyncHandler.SubOpUpdateTab);
        writer.Write(tabIndex);
        writer.Write(iconId);
        writer.Write(hue);
        writer.Write((byte)nameBytes.Length);
        writer.Write(nameBytes);
        return buf;
    }

    private static byte[] BuildTooltipRequestPayload(uint itemSerial)
    {
        var buf = new byte[4];
        var writer = new SpanWriter(buf);
        writer.Write(itemSerial);
        return buf;
    }

    private static byte[] FindLastModernFrame(byte[] stream, byte expectedOp)
    {
        byte[] last = null;
        for (var i = 0; i + 5 <= stream.Length; i++)
        {
            if (stream[i] != ModernProtocolPackets.PacketId || stream[i + 3] != ModernProtocolPackets.SubcommandId)
            {
                continue;
            }

            var len = (stream[i + 1] << 8) | stream[i + 2];
            if (len < 5 || i + len > stream.Length)
            {
                continue;
            }

            if (stream[i + 4] == expectedOp)
            {
                last = stream.AsSpan(i, len).ToArray();
                i += len - 1;
            }
        }

        return last;
    }

    private static ParsedStashSnapshot ParseStashSnapshot(byte[] frame)
    {
        Assert.NotNull(frame);
        Assert.True(frame.Length >= 11);
        Assert.Equal(ModernProtocolPackets.PacketId, frame[0]);
        Assert.Equal(ModernProtocolPackets.SubcommandId, frame[3]);
        Assert.Equal(ModernProtocolPackets.OpStashTabSync, frame[4]);

        var reader = new SpanReader(frame.AsSpan(5));
        var subOp = reader.ReadByte();
        Assert.Equal(StashTabSyncHandler.SubOpSnapshot, subOp);

        var bankSerial = reader.ReadUInt32();
        var tabCount = reader.ReadByte();
        var tabs = new List<ParsedStashTab>(tabCount);

        for (var i = 0; i < tabCount; i++)
        {
            var tabIndex = reader.ReadByte();
            var containerSerial = reader.ReadUInt32();
            var iconId = reader.ReadUInt16();
            var hue = reader.ReadUInt16();
            var nameLen = reader.ReadByte();
            var nameBytes = new byte[nameLen];
            for (var b = 0; b < nameLen; b++)
            {
                nameBytes[b] = reader.ReadByte();
            }

            tabs.Add(new ParsedStashTab(tabIndex, containerSerial, iconId, hue, Encoding.UTF8.GetString(nameBytes)));
        }

        Assert.Equal(0, reader.Remaining);
        return new ParsedStashSnapshot(bankSerial, tabs);
    }

    private static ParsedTooltipSnapshot ParseTooltipSnapshot(byte[] frame)
    {
        Assert.NotNull(frame);
        Assert.True(frame.Length >= 5 + StructuredTooltipHandler.SnapshotHeaderSize);
        Assert.Equal(ModernProtocolPackets.PacketId, frame[0]);
        Assert.Equal(ModernProtocolPackets.SubcommandId, frame[3]);
        Assert.Equal(ModernProtocolPackets.OpStructuredItemTooltip, frame[4]);

        var reader = new SpanReader(frame.AsSpan(5));
        var itemSerial = reader.ReadUInt32();
        var revisionSeq = reader.ReadUInt32();
        var oplHash = reader.ReadUInt32();
        var slotKind = (TooltipSlotKind)reader.ReadByte();
        var rarity = (TooltipRarity)reader.ReadByte();
        var statCount = reader.ReadUInt16();

        var stats = new List<TooltipStatEntry>(statCount);
        for (var i = 0; i < statCount; i++)
        {
            var statId = (TooltipStatId)reader.ReadUInt16();
            var value = reader.ReadInt32();
            var maxValue = reader.ReadInt32();
            stats.Add(new TooltipStatEntry(statId, value, maxValue));
        }

        Assert.Equal(0, reader.Remaining);
        return new ParsedTooltipSnapshot(itemSerial, revisionSeq, oplHash, slotKind, rarity, stats, frame.Length);
    }
}
