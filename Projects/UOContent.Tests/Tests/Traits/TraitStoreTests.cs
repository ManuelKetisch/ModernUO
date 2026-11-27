using System;
using System.Collections.Generic;
using System.IO;
using Server.Engines.DataDriven;
using Server.Engines.Traits;
using Server.Items;
using Server.Mobiles;
using Xunit;

namespace Server.Tests.Traits;

[Collection("Sequential UOContent Tests")]
public sealed class TraitStoreTests : IDisposable
{
    private readonly List<Item> _items = new();
    private readonly List<Mobile> _mobiles = new();

    private sealed class TransientTestItem : Item
    {
        public TransientTestItem() : base(0x0E76)
        {
        }

        public override bool SkipSerialization => true;
    }

    private sealed class TransientTestCreature : DataDrivenCreature
    {
        public TransientTestCreature() : base("britannia_ash_raider")
        {
        }

        public override bool SkipSerialization => true;
    }

    public TraitStoreTests()
    {
        TraitStore.ClearAllForTesting();
    }

    public void Dispose()
    {
        for (var i = 0; i < _items.Count; i++)
        {
            var item = _items[i];
            if (item is { Deleted: false })
            {
                item.Delete();
            }
        }

        for (var i = 0; i < _mobiles.Count; i++)
        {
            var mobile = _mobiles[i];
            if (mobile is { Deleted: false })
            {
                mobile.Delete();
            }
        }

        TraitStore.ClearAllForTesting();
    }

    private T TrackItem<T>(T item) where T : Item
    {
        _items.Add(item);
        return item;
    }

    private T TrackMobile<T>(T mobile) where T : Mobile
    {
        _mobiles.Add(mobile);
        return mobile;
    }

    [Fact]
    public void AttachQueryMutateRemove_ItemAndMobile_WorksEndToEnd()
    {
        var sword = TrackItem(new Longsword());
        var player = TrackMobile(new PlayerMobile());

        Assert.False(TraitStore.HasTraits(sword));
        Assert.False(TraitStore.TryGet(sword, out _));

        var swordBag = TraitStore.GetOrCreate(sword);
        Assert.NotNull(swordBag);
        Assert.True(swordBag.IsEmpty);
        // Empty bags are not treated as active traits.
        Assert.False(TraitStore.HasTraits(sword));

        swordBag.MaxSockets = 2;
        Assert.True(swordBag.TryAddSocket("ruby_of_might"));
        Assert.True(swordBag.TryAddSocket("sapphire_of_haste"));
        Assert.False(swordBag.TryAddSocket("emerald_overflow"));
        Assert.Equal(2, swordBag.FilledSocketCount);

        swordBag.RelicTier = 3;
        swordBag.SetAffix("fire_damage_pct", 15, "ember");
        swordBag.SetAffix("armor_penalty", -5);
        Assert.True(swordBag.AddTag("boss_slayer"));
        Assert.True(swordBag.HasTag("boss_slayer"));

        Assert.True(TraitStore.HasTraits(sword));
        Assert.True(TraitStore.TryGet(sword, out var fetchedSwordBag));
        Assert.Same(swordBag, fetchedSwordBag);
        Assert.True(fetchedSwordBag.TryGetAffix("fire_damage_pct", out var fireAffix));
        Assert.Equal(15, fireAffix.Value);
        Assert.Equal("ember", fireAffix.Tag);
        Assert.True(fetchedSwordBag.TryGetAffix("armor_penalty", out var penaltyAffix));
        Assert.Equal(-5, penaltyAffix.Value);
        Assert.Null(penaltyAffix.Tag);

        Assert.True(fetchedSwordBag.RemoveSocketAt(0));
        Assert.Single(fetchedSwordBag.Sockets);
        Assert.Equal("sapphire_of_haste", fetchedSwordBag.Sockets[0]);
        Assert.True(fetchedSwordBag.RemoveAffix("armor_penalty"));
        Assert.False(fetchedSwordBag.TryGetAffix("armor_penalty", out _));
        Assert.True(fetchedSwordBag.RemoveTag("boss_slayer"));
        Assert.False(fetchedSwordBag.HasTag("boss_slayer"));

        var playerBag = TraitStore.GetOrCreate(player);
        Assert.NotNull(playerBag);
        playerBag.AddTag("season_1_champion");
        Assert.True(TraitStore.HasTraits(player));
        Assert.True(TraitStore.TryGet(player, out var fetchedPlayerBag));
        Assert.True(fetchedPlayerBag.HasTag("season_1_champion"));

        Assert.True(TraitStore.Remove(sword));
        Assert.False(TraitStore.HasTraits(sword));
        Assert.False(TraitStore.Remove(sword));

        Assert.True(TraitStore.Remove(player));
        Assert.False(TraitStore.HasTraits(player));
    }

    [Fact]
    public void GenerationGuard_RecycledSerial_DifferentTypeHash_RejectsAndPurges()
    {
        var sword = TrackItem(new Longsword());

        var staleBag = new TraitBag { RelicTier = 4 };
        staleBag.AddTag("stale_dagger_trait");
        TraitStore.InjectRawEntryForTesting(
            sword.Serial,
            new TraitEntry(AssemblyHandler.GetTypeHash(typeof(Dagger)), sword.Created.Ticks, staleBag)
        );

        Assert.True(TraitStore.ContainsRawSerialForTesting(sword.Serial));
        Assert.False(TraitStore.TryGet(sword, out _));
        Assert.False(TraitStore.ContainsRawSerialForTesting(sword.Serial));

        // Re-inject stale entry and verify GetOrCreate replaces it cleanly.
        TraitStore.InjectRawEntryForTesting(
            sword.Serial,
            new TraitEntry(AssemblyHandler.GetTypeHash(typeof(Dagger)), sword.Created.Ticks, staleBag)
        );

        var freshBag = TraitStore.GetOrCreate(sword);
        Assert.NotNull(freshBag);
        Assert.NotSame(staleBag, freshBag);
        Assert.Equal(0, freshBag.RelicTier);
        Assert.False(freshBag.HasTag("stale_dagger_trait"));
    }

    [Fact]
    public void GenerationGuard_RecycledSerial_SameTypeDifferentCreatedTicks_RejectsAndPurges()
    {
        var sword = TrackItem(new Longsword());

        var staleBag = new TraitBag { RelicTier = 2 };
        staleBag.AddTag("prior_generation_sword");
        TraitStore.InjectRawEntryForTesting(
            sword.Serial,
            new TraitEntry(AssemblyHandler.GetTypeHash(typeof(Longsword)), sword.Created.Ticks - 1, staleBag)
        );

        Assert.True(TraitStore.ContainsRawSerialForTesting(sword.Serial));
        Assert.False(TraitStore.TryGet(sword, out _));
        Assert.False(TraitStore.ContainsRawSerialForTesting(sword.Serial));

        TraitStore.InjectRawEntryForTesting(
            sword.Serial,
            new TraitEntry(AssemblyHandler.GetTypeHash(typeof(Longsword)), sword.Created.Ticks - 1, staleBag)
        );

        var freshBag = TraitStore.GetOrCreate(sword);
        Assert.NotNull(freshBag);
        Assert.NotSame(staleBag, freshBag);
        Assert.False(freshBag.HasTag("prior_generation_sword"));
    }

    [Fact]
    public void DeleteEvents_PlayerMobileAndBaseCreature_RemoveTraitsImmediately()
    {
        var player = TrackMobile(new PlayerMobile());
        var creature = TrackMobile(new DataDrivenCreature("britannia_ash_raider"));

        TraitStore.GetOrCreate(player).AddTag("player_cosmetic");
        TraitStore.GetOrCreate(creature).AddTag("elite_encounter");

        Assert.True(TraitStore.ContainsRawSerialForTesting(player.Serial));
        Assert.True(TraitStore.ContainsRawSerialForTesting(creature.Serial));

        player.Delete();
        Assert.False(TraitStore.ContainsRawSerialForTesting(player.Serial));

        creature.Delete();
        Assert.False(TraitStore.ContainsRawSerialForTesting(creature.Serial));
    }

    [Fact]
    public void DeletedAndSkipSerializationEntities_AreRejectedAndNeverPersisted()
    {
        var deletedSword = TrackItem(new Longsword());
        deletedSword.Delete();

        Assert.Null(TraitStore.GetOrCreate(deletedSword));
        Assert.False(TraitStore.TryGet(deletedSword, out _));
        Assert.False(TraitStore.HasTraits(deletedSword));

        var transientItem = TrackItem(new TransientTestItem());
        var transientCreature = TrackMobile(new TransientTestCreature());

        Assert.Null(TraitStore.GetOrCreate(transientItem));
        Assert.False(TraitStore.TryGet(transientItem, out _));
        Assert.False(TraitStore.HasTraits(transientItem));

        Assert.Null(TraitStore.GetOrCreate(transientCreature));
        Assert.False(TraitStore.TryGet(transientCreature, out _));
        Assert.False(TraitStore.HasTraits(transientCreature));
    }

    [Fact]
    public void Serialize_IsReadOnlyAndSkipsDeadSkipSerializationEmptyAndMismatchedEntries()
    {
        var liveSword = TrackItem(new Longsword());
        var deadSword = TrackItem(new Longsword());
        var transientItem = TrackItem(new TransientTestItem());
        var emptyBagSword = TrackItem(new Longsword());
        var mismatchedSword = TrackItem(new Longsword());

        var liveBag = TraitStore.GetOrCreate(liveSword);
        liveBag.MaxSockets = 1;
        liveBag.TryAddSocket("diamond_of_focus");
        liveBag.RelicTier = 2;

        var deadBag = TraitStore.GetOrCreate(deadSword);
        deadBag.AddTag("should_be_skipped");
        deadSword.Delete();

        var transientBag = new TraitBag { RelicTier = 5 };
        transientBag.AddTag("transient_must_not_persist");
        TraitStore.InjectRawEntryForTesting(
            transientItem.Serial,
            new TraitEntry(
                AssemblyHandler.GetTypeHash(transientItem.GetType()),
                transientItem.Created.Ticks,
                transientBag
            )
        );

        // Empty bag attached to a live item must not be serialized.
        _ = TraitStore.GetOrCreate(emptyBagSword);

        // Stale generation-mismatched entry must not be serialized.
        var mismatchedBag = new TraitBag { RelicTier = 3 };
        mismatchedBag.AddTag("stale_generation");
        TraitStore.InjectRawEntryForTesting(
            mismatchedSword.Serial,
            new TraitEntry(
                AssemblyHandler.GetTypeHash(typeof(Dagger)),
                mismatchedSword.Created.Ticks,
                mismatchedBag
            )
        );

        Assert.Equal(5, TraitStore.Count);

        var persistence = new TraitStore();
        try
        {
            var writer = new BufferWriter(true);
            persistence.Serialize(writer);

            // Background Serialize MUST NOT mutate _entries.
            Assert.Equal(5, TraitStore.Count);
            Assert.True(TraitStore.ContainsRawSerialForTesting(liveSword.Serial));
            Assert.True(TraitStore.ContainsRawSerialForTesting(deadSword.Serial));
            Assert.True(TraitStore.ContainsRawSerialForTesting(transientItem.Serial));
            Assert.True(TraitStore.ContainsRawSerialForTesting(emptyBagSword.Serial));
            Assert.True(TraitStore.ContainsRawSerialForTesting(mismatchedSword.Serial));

            TraitStore.ClearAllForTesting();
            var bytes = writer.Buffer.AsSpan(0, (int)writer.Position).ToArray();
            var reader = new BufferReader(bytes);
            persistence.Deserialize(reader);
            Assert.Equal(writer.Position, reader.Position);

            // Only the live valid entity should have been serialized into the stream.
            Assert.Equal(1, TraitStore.Count);
            Assert.True(TraitStore.TryGet(liveSword, out var restored));
            Assert.Equal(1, restored.MaxSockets);
            Assert.Equal("diamond_of_focus", restored.Sockets[0]);
            Assert.Equal(2, restored.RelicTier);
            Assert.False(TraitStore.ContainsRawSerialForTesting(deadSword.Serial));
            Assert.False(TraitStore.ContainsRawSerialForTesting(transientItem.Serial));
            Assert.False(TraitStore.ContainsRawSerialForTesting(emptyBagSword.Serial));
            Assert.False(TraitStore.ContainsRawSerialForTesting(mismatchedSword.Serial));
        }
        finally
        {
            persistence.Unregister();
        }
    }

    [Fact]
    public void SerializeDeserializePostDeserialize_RoundTrip_RestoresValidItemAndMobileAndDropsOrphans()
    {
        var liveSword = TrackItem(new Longsword());
        var livePlayer = TrackMobile(new PlayerMobile());
        var deletedBeforeReload = TrackItem(new Longsword());
        var recycledTicksSword = TrackItem(new Longsword());

        var liveBag = TraitStore.GetOrCreate(liveSword);
        liveBag.MaxSockets = 3;
        liveBag.TryAddSocket("rune_sol");
        liveBag.TryAddSocket("rune_eth");
        liveBag.RelicTier = 5;
        liveBag.SetAffix("crit_chance", 12, "precision");
        liveBag.SetAffix("swing_penalty", -3);
        liveBag.AddTag("mythic_drop");
        liveBag.AddTag("visual_ember_aura");

        var playerBag = TraitStore.GetOrCreate(livePlayer);
        playerBag.RelicTier = 1;
        playerBag.SetAffix("season_bonus", 10, "s1");
        playerBag.AddTag("dungeon_conqueror");

        TraitStore.GetOrCreate(deletedBeforeReload).AddTag("will_be_deleted");
        TraitStore.GetOrCreate(recycledTicksSword).AddTag("will_have_mismatched_ticks");

        var persistence = new TraitStore();
        try
        {
            var writer = new BufferWriter(true);
            persistence.Serialize(writer);

            // Simulate world state changes before reload.
            deletedBeforeReload.Delete();
            recycledTicksSword.Created = recycledTicksSword.Created.AddSeconds(10);

            TraitStore.ClearAllForTesting();
            var bytes = writer.Buffer.AsSpan(0, (int)writer.Position).ToArray();
            var reader = new BufferReader(bytes);
            persistence.Deserialize(reader);
            Assert.Equal(writer.Position, reader.Position);
            Assert.Equal(4, TraitStore.Count);

            persistence.PostDeserialize();
            Assert.Equal(2, TraitStore.Count);

            Assert.True(TraitStore.TryGet(liveSword, out var restored));
            Assert.Equal(3, restored.MaxSockets);
            Assert.Equal(2, restored.FilledSocketCount);
            Assert.Equal("rune_sol", restored.Sockets[0]);
            Assert.Equal("rune_eth", restored.Sockets[1]);
            Assert.Equal(5, restored.RelicTier);
            Assert.True(restored.TryGetAffix("crit_chance", out var crit));
            Assert.Equal(12, crit.Value);
            Assert.Equal("precision", crit.Tag);
            Assert.True(restored.TryGetAffix("swing_penalty", out var penalty));
            Assert.Equal(-3, penalty.Value);
            Assert.Null(penalty.Tag);
            Assert.True(restored.HasTag("mythic_drop"));
            Assert.True(restored.HasTag("visual_ember_aura"));

            Assert.True(TraitStore.TryGet(livePlayer, out var restoredPlayer));
            Assert.Equal(1, restoredPlayer.RelicTier);
            Assert.True(restoredPlayer.TryGetAffix("season_bonus", out var seasonBonus));
            Assert.Equal(10, seasonBonus.Value);
            Assert.Equal("s1", seasonBonus.Tag);
            Assert.True(restoredPlayer.HasTag("dungeon_conqueror"));

            Assert.False(TraitStore.ContainsRawSerialForTesting(deletedBeforeReload.Serial));
            Assert.False(TraitStore.ContainsRawSerialForTesting(recycledTicksSword.Serial));
        }
        finally
        {
            persistence.Unregister();
        }
    }

    [Fact]
    public void Deserialize_CorruptPayloads_ThrowAndClearStore()
    {
        var liveSword = TrackItem(new Longsword());
        var persistence = new TraitStore();
        try
        {
            // Bad magic header.
            var badMagicWriter = new BufferWriter(true);
            badMagicWriter.Write(0xDEADBEEFu);
            badMagicWriter.Write(TraitStore.CurrentVersion);
            Assert.Throws<InvalidDataException>(
                () => persistence.Deserialize(
                    new BufferReader(badMagicWriter.Buffer.AsSpan(0, (int)badMagicWriter.Position).ToArray())
                )
            );
            Assert.Equal(0, TraitStore.Count);

            // Unsupported version.
            var badVersionWriter = new BufferWriter(true);
            badVersionWriter.Write(TraitStore.FileMagic);
            badVersionWriter.Write(TraitStore.CurrentVersion + 99);
            Assert.Throws<InvalidDataException>(
                () => persistence.Deserialize(
                    new BufferReader(badVersionWriter.Buffer.AsSpan(0, (int)badVersionWriter.Position).ToArray())
                )
            );
            Assert.Equal(0, TraitStore.Count);

            // socketCount > maxSockets.
            var badSocketsWriter = new BufferWriter(true);
            badSocketsWriter.Write(TraitStore.FileMagic);
            badSocketsWriter.Write(TraitStore.CurrentVersion);
            badSocketsWriter.WriteEncodedInt(1);
            badSocketsWriter.Write(liveSword.Serial);
            badSocketsWriter.Write(AssemblyHandler.GetTypeHash(liveSword.GetType()));
            badSocketsWriter.Write(liveSword.Created.Ticks);
            badSocketsWriter.Write((byte)1); // TraitBag version
            badSocketsWriter.WriteEncodedInt(1); // maxSockets = 1
            badSocketsWriter.WriteEncodedInt(2); // socketCount = 2 > maxSockets
            Assert.Throws<InvalidDataException>(
                () => persistence.Deserialize(
                    new BufferReader(badSocketsWriter.Buffer.AsSpan(0, (int)badSocketsWriter.Position).ToArray())
                )
            );
            Assert.Equal(0, TraitStore.Count);

            // Oversized affixCount > MaxAllowedAffixes.
            var badAffixCountWriter = new BufferWriter(true);
            badAffixCountWriter.Write(TraitStore.FileMagic);
            badAffixCountWriter.Write(TraitStore.CurrentVersion);
            badAffixCountWriter.WriteEncodedInt(1);
            badAffixCountWriter.Write(liveSword.Serial);
            badAffixCountWriter.Write(AssemblyHandler.GetTypeHash(liveSword.GetType()));
            badAffixCountWriter.Write(liveSword.Created.Ticks);
            badAffixCountWriter.Write((byte)1); // TraitBag version
            badAffixCountWriter.WriteEncodedInt(0); // maxSockets
            badAffixCountWriter.WriteEncodedInt(0); // socketCount
            badAffixCountWriter.WriteEncodedInt(0); // relicTier
            badAffixCountWriter.WriteEncodedInt(TraitBag.MaxAllowedAffixes + 1);
            Assert.Throws<InvalidDataException>(
                () => persistence.Deserialize(
                    new BufferReader(badAffixCountWriter.Buffer.AsSpan(0, (int)badAffixCountWriter.Position).ToArray())
                )
            );
            Assert.Equal(0, TraitStore.Count);

            // Oversized tagCount > MaxAllowedTags.
            var badTagCountWriter = new BufferWriter(true);
            badTagCountWriter.Write(TraitStore.FileMagic);
            badTagCountWriter.Write(TraitStore.CurrentVersion);
            badTagCountWriter.WriteEncodedInt(1);
            badTagCountWriter.Write(liveSword.Serial);
            badTagCountWriter.Write(AssemblyHandler.GetTypeHash(liveSword.GetType()));
            badTagCountWriter.Write(liveSword.Created.Ticks);
            badTagCountWriter.Write((byte)1); // TraitBag version
            badTagCountWriter.WriteEncodedInt(0); // maxSockets
            badTagCountWriter.WriteEncodedInt(0); // socketCount
            badTagCountWriter.WriteEncodedInt(0); // relicTier
            badTagCountWriter.WriteEncodedInt(0); // affixCount
            badTagCountWriter.WriteEncodedInt(TraitBag.MaxAllowedTags + 1);
            Assert.Throws<InvalidDataException>(
                () => persistence.Deserialize(
                    new BufferReader(badTagCountWriter.Buffer.AsSpan(0, (int)badTagCountWriter.Position).ToArray())
                )
            );
            Assert.Equal(0, TraitStore.Count);

            // Truncated stream (only 2 bytes).
            Assert.ThrowsAny<Exception>(
                () => persistence.Deserialize(new BufferReader(new byte[] { 0x52, 0x54 }))
            );
            Assert.Equal(0, TraitStore.Count);
        }
        finally
        {
            persistence.Unregister();
        }
    }

    [Fact]
    public void PruneStep_RemovesOrphanedItemsAcrossBoundedCursorSweeps()
    {
        Assert.Equal(0, TraitStore.PruneStep(2));

        var items = new Item[6];
        for (var i = 0; i < items.Length; i++)
        {
            items[i] = TrackItem(new Longsword());
            TraitStore.GetOrCreate(items[i]).AddTag($"item_{i}");
        }

        // Delete alternating items to exercise cursor advancement and wraparound.
        items[0].Delete();
        items[2].Delete();
        items[5].Delete();

        var totalPruned = 0;
        for (var sweep = 0; sweep < 5; sweep++)
        {
            totalPruned += TraitStore.PruneStep(2);
        }

        Assert.Equal(3, totalPruned);
        Assert.Equal(3, TraitStore.Count);

        Assert.False(TraitStore.ContainsRawSerialForTesting(items[0].Serial));
        Assert.True(TraitStore.HasTraits(items[1]));
        Assert.False(TraitStore.ContainsRawSerialForTesting(items[2].Serial));
        Assert.True(TraitStore.HasTraits(items[3]));
        Assert.True(TraitStore.HasTraits(items[4]));
        Assert.False(TraitStore.ContainsRawSerialForTesting(items[5].Serial));
    }
}
