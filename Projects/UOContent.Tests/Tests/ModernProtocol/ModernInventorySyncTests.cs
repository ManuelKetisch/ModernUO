using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using Server.Engines.ModernProtocol;
using Server.Items;
using Server.Mobiles;
using Server.Network;
using Xunit;

namespace Server.Tests.ModernProtocol;

[Collection("Sequential UOContent Tests")]
public sealed class ModernInventorySyncTests : IDisposable
{
    private readonly IDisposable _isolationScope;
    private readonly ModernProtocolTestSession _session;
    private readonly ContainerSubContainerAddedHandler _savedSubContainerHandler;
    private readonly bool _savedOplEnabled;

    public ModernInventorySyncTests()
    {
        _savedSubContainerHandler = Container.SubContainerAddedHandler;
        _savedOplEnabled = ObjectPropertyList.Enabled;
        ObjectPropertyList.Enabled = true;

        _isolationScope = ModernProtocolRouter.PushTestIsolationScope();
        ModernInventorySync.RegisterHandlers();
        _session = new ModernProtocolTestSession();
    }

    public void Dispose()
    {
        _session.Dispose();
        _isolationScope.Dispose();
        Container.SubContainerAddedHandler = _savedSubContainerHandler;
        ObjectPropertyList.Enabled = _savedOplEnabled;
    }

    private Backpack SetupPlayerWithBackpack(PlayerMobile player, Point3D location, Map map)
    {
        var ns = player.NetState;
        if (ns != null)
        {
            player.NetState = null;
        }

        player.Body = 0x190;
        player.Race = Race.Human;
        player.RawStr = 100;
        player.RawDex = 100;
        player.RawInt = 100;
        player.Hits = player.HitsMax;
        player.MoveToWorld(location, map);

        var backpack = _session.TrackItem(new Backpack());
        player.AddItem(backpack);

        if (ns != null)
        {
            player.NetState = ns;
            ns.Mobile = player;
        }

        Item.ProcessDeltaQueue();
        Mobile.ProcessDeltaQueue();
        if (ns != null)
        {
            ModernProtocolTestHelpers.ClearSendBuffer(ns);
        }

        return backpack;
    }

    private static byte[] BuildSyncPayload(Serial containerSerial)
    {
        var payload = new byte[ModernInventorySync.RequestPayloadSize];
        BinaryPrimitives.WriteUInt32BigEndian(payload, containerSerial.Value);
        return payload;
    }

    private readonly record struct ContainerContentItem(Serial Serial, Serial ParentSerial, ushort Amount);

    private sealed class ParsedPackets
    {
        public int DisplayContainer0x24Count { get; set; }
        public List<List<ContainerContentItem>> ContainerContents0x3C { get; } = [];
        public List<ContainerContentItem> ContentUpdates0x25 { get; } = [];
        public List<Serial> RemoveEntities0x1D { get; } = [];
        public List<Serial> OplInfos0xDC { get; } = [];
        public List<Serial> EquipUpdates0x2E { get; } = [];
        public List<(byte PacketId, Serial PrimarySerial)> Timeline { get; } = [];
    }

    private static ParsedPackets ParseStream(byte[] bytes, NetState ns)
    {
        var result = new ParsedPackets();
        var grid = ns.ContainerGridLines;
        var hs = ns.HighSeas;
        var pos = 0;

        while (pos < bytes.Length)
        {
            var id = bytes[pos];
            switch (id)
            {
                case 0xF0:
                case 0xD6:
                case 0xBF:
                case 0x1A:
                case 0x78:
                case 0x11:
                {
                    Assert.True(pos + 3 <= bytes.Length, $"Truncated variable packet 0x{id:X2} at offset {pos}");
                    var len = BinaryPrimitives.ReadUInt16BigEndian(bytes.AsSpan(pos + 1, 2));
                    Assert.True(len >= 3 && pos + len <= bytes.Length, $"Invalid length {len} for packet 0x{id:X2}");
                    result.Timeline.Add((id, Serial.Zero));
                    pos += len;
                    break;
                }

                case 0x3C:
                {
                    Assert.True(pos + 5 <= bytes.Length, $"Truncated 0x3C header at offset {pos}");
                    var len = BinaryPrimitives.ReadUInt16BigEndian(bytes.AsSpan(pos + 1, 2));
                    var count = BinaryPrimitives.ReadUInt16BigEndian(bytes.AsSpan(pos + 3, 2));
                    Assert.True(len >= 5 && pos + len <= bytes.Length, $"Invalid 0x3C length {len}");

                    var entrySize = grid ? 20 : 19;
                    var entries = new List<ContainerContentItem>(count);
                    var cursor = pos + 5;
                    Serial containerSerial = Serial.Zero;

                    for (var i = 0; i < count; i++)
                    {
                        var itemSerial = (Serial)BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(cursor, 4));
                        var amount = BinaryPrimitives.ReadUInt16BigEndian(bytes.AsSpan(cursor + 7, 2));
                        var parentOffset = grid ? 14 : 13;
                        var parentSerial = (Serial)BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(cursor + parentOffset, 4));
                        containerSerial = parentSerial;
                        entries.Add(new ContainerContentItem(itemSerial, parentSerial, amount));
                        cursor += entrySize;
                    }

                    Assert.Equal(pos + len, cursor);
                    result.ContainerContents0x3C.Add(entries);
                    result.Timeline.Add((0x3C, containerSerial));
                    pos += len;
                    break;
                }

                case 0x24:
                {
                    var len = hs ? 9 : 7;
                    Assert.True(pos + len <= bytes.Length, $"Truncated 0x24 at offset {pos}");
                    var contSerial = (Serial)BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(pos + 1, 4));
                    result.DisplayContainer0x24Count++;
                    result.Timeline.Add((0x24, contSerial));
                    pos += len;
                    break;
                }

                case 0x25:
                {
                    var len = grid ? 21 : 20;
                    Assert.True(pos + len <= bytes.Length, $"Truncated 0x25 at offset {pos}");
                    var itemSerial = (Serial)BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(pos + 1, 4));
                    var amount = BinaryPrimitives.ReadUInt16BigEndian(bytes.AsSpan(pos + 8, 2));
                    var parentOffset = grid ? 15 : 14;
                    var parentSerial = (Serial)BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(pos + parentOffset, 4));
                    result.ContentUpdates0x25.Add(new ContainerContentItem(itemSerial, parentSerial, amount));
                    result.Timeline.Add((0x25, itemSerial));
                    pos += len;
                    break;
                }

                case 0x1D:
                {
                    Assert.True(pos + 5 <= bytes.Length, $"Truncated 0x1D at offset {pos}");
                    var serial = (Serial)BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(pos + 1, 4));
                    result.RemoveEntities0x1D.Add(serial);
                    result.Timeline.Add((0x1D, serial));
                    pos += 5;
                    break;
                }

                case 0xDC:
                {
                    Assert.True(pos + 9 <= bytes.Length, $"Truncated 0xDC at offset {pos}");
                    var serial = (Serial)BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(pos + 1, 4));
                    result.OplInfos0xDC.Add(serial);
                    result.Timeline.Add((0xDC, serial));
                    pos += 9;
                    break;
                }

                case 0x2E:
                {
                    Assert.True(pos + 15 <= bytes.Length, $"Truncated 0x2E at offset {pos}");
                    var serial = (Serial)BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(pos + 1, 4));
                    result.EquipUpdates0x2E.Add(serial);
                    result.Timeline.Add((0x2E, serial));
                    pos += 15;
                    break;
                }

                case 0x54: // PlaySound (12 bytes)
                {
                    Assert.True(pos + 12 <= bytes.Length, $"Truncated 0x54 at offset {pos}");
                    pos += 12;
                    break;
                }

                case 0x27: // LiftReject (2 bytes)
                {
                    Assert.True(pos + 2 <= bytes.Length, $"Truncated 0x27 at offset {pos}");
                    pos += 2;
                    break;
                }

                case 0x4F: // GlobalLightLevel (2 bytes)
                {
                    Assert.True(pos + 2 <= bytes.Length, $"Truncated 0x4F at offset {pos}");
                    pos += 2;
                    break;
                }

                case 0x4E: // PersonalLightLevel (6 bytes)
                {
                    Assert.True(pos + 6 <= bytes.Length, $"Truncated 0x4E at offset {pos}");
                    pos += 6;
                    break;
                }

                default:
                    throw new InvalidOperationException($"Unexpected UO packet ID 0x{id:X2} at stream offset {pos}.");
            }
        }

        return result;
    }

    [Fact]
    public void HandshakeWithCapSilentInventorySync_EmitsSilent0x3CInBfsOrder_WithZero0x24AndOplInfo()
    {
        var backpack = SetupPlayerWithBackpack(_session.Player, new Point3D(1400, 1600, 0), Map.Felucca);

        var gold = _session.TrackItem(new Gold(250));
        var bagA = _session.TrackItem(new Bag());
        var potion = _session.TrackItem(new HealPotion());
        var pouchB = _session.TrackItem(new Pouch());
        var reagent = _session.TrackItem(new BlackPearl(15));

        pouchB.DropItem(reagent);
        bagA.DropItem(potion);
        bagA.DropItem(pouchB);
        backpack.DropItem(gold);
        backpack.DropItem(bagA);

        Item.ProcessDeltaQueue();
        _session.ClearSendBuffer();

        Assert.Null(backpack.Openers);
        Assert.Null(bagA.Openers);
        Assert.Null(pouchB.Openers);

        // Handshake advertising Cap_SilentInventorySync triggers immediate silent recursive sync.
        var hello = ModernProtocolTestHelpers.BuildHelloFrame(
            clientProtoVer: 1,
            requestedCapFlags: ModernClientCaps.Cap_SilentInventorySync
        );
        ModernProtocolTestHelpers.DispatchWireFrame(_session.NetState, hello);

        var parsed = ParseStream(_session.DrainSentBytes(), _session.NetState);

        // ZERO 0x24 DisplayContainer popups!
        Assert.Equal(0, parsed.DisplayContainer0x24Count);

        // Exactly 3 0x3C packets in strict parent-before-child BFS order: Backpack -> bagA -> pouchB.
        Assert.Equal(3, parsed.ContainerContents0x3C.Count);

        Assert.All(parsed.ContainerContents0x3C[0], e => Assert.Equal(backpack.Serial, e.ParentSerial));
        Assert.Contains(parsed.ContainerContents0x3C[0], e => e.Serial == gold.Serial && e.Amount == 250);
        Assert.Contains(parsed.ContainerContents0x3C[0], e => e.Serial == bagA.Serial);

        Assert.All(parsed.ContainerContents0x3C[1], e => Assert.Equal(bagA.Serial, e.ParentSerial));
        Assert.Contains(parsed.ContainerContents0x3C[1], e => e.Serial == potion.Serial);
        Assert.Contains(parsed.ContainerContents0x3C[1], e => e.Serial == pouchB.Serial);

        Assert.All(parsed.ContainerContents0x3C[2], e => Assert.Equal(pouchB.Serial, e.ParentSerial));
        Assert.Contains(parsed.ContainerContents0x3C[2], e => e.Serial == reagent.Serial && e.Amount == 15);

        // OPL 0xDC emitted for Backpack and all synced items/sub-bags.
        Assert.Contains(backpack.Serial, parsed.OplInfos0xDC);
        Assert.Contains(gold.Serial, parsed.OplInfos0xDC);
        Assert.Contains(bagA.Serial, parsed.OplInfos0xDC);
        Assert.Contains(potion.Serial, parsed.OplInfos0xDC);
        Assert.Contains(pouchB.Serial, parsed.OplInfos0xDC);
        Assert.Contains(reagent.Serial, parsed.OplInfos0xDC);

        // Silent sync never touches Openers.
        Assert.Null(backpack.Openers);
        Assert.Null(bagA.Openers);
        Assert.Null(pouchB.Openers);
    }

    [Fact]
    public void LockedTrappedSpecialAndExternalContainers_AreSkipped_WithoutTriggeringTrapsOrLeakingContents()
    {
        var backpack = SetupPlayerWithBackpack(_session.Player, new Point3D(1410, 1600, 0), Map.Felucca);
        _session.Player.RawStr = 100;
        _session.Player.Hits = _session.Player.HitsMax;
        var initialHits = _session.Player.Hits;

        var safeBag = _session.TrackItem(new Bag());
        var safeGold = _session.TrackItem(new Gold(50));
        safeBag.DropItem(safeGold);
        backpack.DropItem(safeBag);

        var lockedBox = _session.TrackItem(new WoodenBox());
        var secretGold = _session.TrackItem(new Gold(999));
        var bagInsideLocked = _session.TrackItem(new Bag());
        var nestedSecret = _session.TrackItem(new Gold(777));
        bagInsideLocked.DropItem(nestedSecret);
        lockedBox.DropItem(secretGold);
        lockedBox.DropItem(bagInsideLocked);
        lockedBox.Locked = true;
        backpack.DropItem(lockedBox);

        var trappedPouch = _session.TrackItem(new Pouch());
        var trappedGem = _session.TrackItem(new Diamond());
        trappedPouch.DropItem(trappedGem);
        trappedPouch.TrapType = TrapType.ExplosionTrap;
        trappedPouch.TrapPower = 50;
        backpack.DropItem(trappedPouch);

        var fishBowl = _session.TrackItem(new FishBowl());
        var fish = _session.TrackItem(new Gold(1));
        fishBowl.DropItem(fish);
        backpack.DropItem(fishBowl);

        // External containers: bank box, ground chest, another player's backpack.
        var bankItem = _session.TrackItem(new Gold(5000));
        _session.Player.BankBox.DropItem(bankItem);

        var worldChest = _session.TrackItem(new WoodenBox());
        var worldLoot = _session.TrackItem(new Gold(300));
        worldChest.DropItem(worldLoot);
        worldChest.MoveToWorld(new Point3D(1411, 1600, 0), Map.Felucca);

        var otherNs = _session.CreateAttachedNetState(out var otherPlayer);
        var otherBackpack = SetupPlayerWithBackpack(otherPlayer, new Point3D(1412, 1600, 0), Map.Felucca);
        var otherSecret = _session.TrackItem(new Gold(42));
        otherBackpack.DropItem(otherSecret);
        ModernProtocolTestHelpers.ClearSendBuffer(otherNs);

        Item.ProcessDeltaQueue();
        _session.ClearSendBuffer();

        ModernProtocolTestHelpers.Negotiate(
            _session.NetState,
            ModernClientCaps.Cap_SilentInventorySync,
            drainWelcome: false
        );
        var parsed = ParseStream(_session.DrainSentBytes(), _session.NetState);

        Assert.Equal(0, parsed.DisplayContainer0x24Count);

        // Only Backpack and safeBag are synced (2 x 0x3C).
        Assert.Equal(2, parsed.ContainerContents0x3C.Count);
        var allSyncedSerials = new HashSet<Serial>();
        foreach (var contItems in parsed.ContainerContents0x3C)
        {
            foreach (var entry in contItems)
            {
                allSyncedSerials.Add(entry.Serial);
            }
        }

        Assert.Contains(safeBag.Serial, allSyncedSerials);
        Assert.Contains(safeGold.Serial, allSyncedSerials);

        // Locked, trapped, special, and external contents MUST NOT be leaked.
        Assert.DoesNotContain(secretGold.Serial, allSyncedSerials);
        Assert.DoesNotContain(bagInsideLocked.Serial, allSyncedSerials);
        Assert.DoesNotContain(nestedSecret.Serial, allSyncedSerials);
        Assert.DoesNotContain(trappedGem.Serial, allSyncedSerials);
        Assert.DoesNotContain(fish.Serial, allSyncedSerials);
        Assert.DoesNotContain(bankItem.Serial, allSyncedSerials);
        Assert.DoesNotContain(worldLoot.Serial, allSyncedSerials);
        Assert.DoesNotContain(otherSecret.Serial, allSyncedSerials);

        // Trap remains untouched and player took zero damage.
        Assert.Equal(TrapType.ExplosionTrap, trappedPouch.TrapType);
        Assert.Equal(initialHits, _session.Player.Hits);

        // Direct 0x0B targeted sync requests against forbidden/locked/trapped/external containers send ZERO packets.
        Serial[] forbiddenTargets =
        [
            lockedBox.Serial,
            bagInsideLocked.Serial,
            trappedPouch.Serial,
            fishBowl.Serial,
            _session.Player.BankBox.Serial,
            worldChest.Serial,
            otherBackpack.Serial
        ];

        var tick = 50_000L;
        ModernProtocolRouter.TickProvider = () => tick;

        foreach (var target in forbiddenTargets)
        {
            tick += 1000;
            ModernProtocolTestHelpers.DispatchBody(
                _session.NetState,
                ModernProtocolPackets.OpInventorySync,
                BuildSyncPayload(target)
            );
            Assert.Empty(_session.DrainSentBytes());
        }

        Assert.Equal(TrapType.ExplosionTrap, trappedPouch.TrapType);
        Assert.Equal(initialHits, _session.Player.Hits);
    }

    [Fact]
    public void VanillaAndUnnegotiatedClients_ReceiveZeroSilent0x3CPackets()
    {
        var backpack = SetupPlayerWithBackpack(_session.Player, new Point3D(1420, 1600, 0), Map.Felucca);
        var bag = _session.TrackItem(new Bag());
        bag.DropItem(_session.TrackItem(new Gold(10)));
        backpack.DropItem(bag);

        var partialNs = _session.CreateAttachedNetState(out var partialPlayer);
        var partialBackpack = SetupPlayerWithBackpack(partialPlayer, new Point3D(1421, 1600, 0), Map.Felucca);
        var partialBag = _session.TrackItem(new Bag());
        partialBag.DropItem(_session.TrackItem(new Gold(20)));
        partialBackpack.DropItem(partialBag);

        Item.ProcessDeltaQueue();
        _session.ClearSendBuffer();
        ModernProtocolTestHelpers.ClearSendBuffer(partialNs);

        // 1. Vanilla client (never sent 0x01 Hello): direct sync and acquiring populated sub-bag emit zero silent 0x3C.
        Assert.Equal(0, ModernInventorySync.SyncPlayerInventorySilently(_session.NetState, _session.Player));
        Assert.Empty(_session.DrainSentBytes());

        var vanillaNewBag = _session.TrackItem(new Bag());
        vanillaNewBag.DropItem(_session.TrackItem(new Gold(30)));
        backpack.DropItem(vanillaNewBag);
        var vanillaAfterDrop = ParseStream(_session.DrainSentBytes(), _session.NetState);
        Assert.Empty(vanillaAfterDrop.ContainerContents0x3C);
        Assert.Equal(0, vanillaAfterDrop.DisplayContainer0x24Count);

        // 2. Negotiated client WITHOUT Cap_SilentInventorySync receives ONLY Welcome, zero 0x3C, and 0x0B is rejected.
        ModernProtocolTestHelpers.Negotiate(partialNs, ModernClientCaps.Cap_CastBar, drainWelcome: false);
        var partialWelcome = ModernProtocolTestHelpers.DrainSentBytes(partialNs);
        Assert.Equal(ModernProtocolPackets.WelcomePacketLength, partialWelcome.Length);

        ModernProtocolTestHelpers.DispatchBody(
            partialNs,
            ModernProtocolPackets.OpInventorySync,
            BuildSyncPayload(Serial.Zero)
        );
        Assert.Empty(ModernProtocolTestHelpers.DrainSentBytes(partialNs));

        var partialNewBag = _session.TrackItem(new Bag());
        partialNewBag.DropItem(_session.TrackItem(new Gold(40)));
        partialBackpack.DropItem(partialNewBag);
        Assert.Empty(ModernProtocolTestHelpers.DrainSentBytes(partialNs));
    }

    [Fact]
    public void AcquiringAndMovingPopulatedSubBag_AutoSyncsWith0x25Before0x3C_AndSkipsLockedOrTrapped()
    {
        var backpack = SetupPlayerWithBackpack(_session.Player, new Point3D(1430, 1600, 0), Map.Felucca);
        var storageBag = _session.TrackItem(new Bag());
        backpack.DropItem(storageBag);

        Item.ProcessDeltaQueue();
        _session.ClearSendBuffer();

        ModernProtocolTestHelpers.Negotiate(_session.NetState, ModernClientCaps.Cap_SilentInventorySync);

        // Acquire a populated 2-level sub-bag into Backpack.
        var lootBag = _session.TrackItem(new Bag());
        var innerPouch = _session.TrackItem(new Pouch());
        var lootGold = _session.TrackItem(new Gold(123));
        innerPouch.DropItem(lootGold);
        lootBag.DropItem(innerPouch);

        backpack.DropItem(lootBag);

        var acquireParsed = ParseStream(_session.DrainSentBytes(), _session.NetState);
        Assert.Equal(0, acquireParsed.DisplayContainer0x24Count);
        Assert.Contains(acquireParsed.ContentUpdates0x25, e => e.Serial == lootBag.Serial && e.ParentSerial == backpack.Serial);
        Assert.Equal(2, acquireParsed.ContainerContents0x3C.Count);
        Assert.Contains(acquireParsed.ContainerContents0x3C[0], e => e.Serial == innerPouch.Serial && e.ParentSerial == lootBag.Serial);
        Assert.Contains(acquireParsed.ContainerContents0x3C[1], e => e.Serial == lootGold.Serial && e.ParentSerial == innerPouch.Serial);

        // Verify strict wire ordering: 0x25(lootBag) BEFORE 0x3C(lootBag) BEFORE 0x3C(innerPouch).
        var idx25Loot = acquireParsed.Timeline.FindIndex(t => t.PacketId == 0x25 && t.PrimarySerial == lootBag.Serial);
        var idx3CLoot = acquireParsed.Timeline.FindIndex(t => t.PacketId == 0x3C && t.PrimarySerial == lootBag.Serial);
        var idx3CInner = acquireParsed.Timeline.FindIndex(t => t.PacketId == 0x3C && t.PrimarySerial == innerPouch.Serial);
        Assert.True(idx25Loot >= 0 && idx3CLoot > idx25Loot && idx3CInner > idx3CLoot);

        Item.ProcessDeltaQueue();
        _session.ClearSendBuffer();

        // Moving lootBag from Backpack into closed storageBag sends 0x1D(lootBag), 0x25(lootBag in storageBag), then silent 0x3Cs.
        storageBag.DropItem(lootBag);

        var moveParsed = ParseStream(_session.DrainSentBytes(), _session.NetState);
        Assert.Equal(0, moveParsed.DisplayContainer0x24Count);
        Assert.Contains(lootBag.Serial, moveParsed.RemoveEntities0x1D);
        Assert.Contains(moveParsed.ContentUpdates0x25, e => e.Serial == lootBag.Serial && e.ParentSerial == storageBag.Serial);
        Assert.Equal(2, moveParsed.ContainerContents0x3C.Count);
        Assert.Contains(moveParsed.ContainerContents0x3C[0], e => e.Serial == innerPouch.Serial && e.ParentSerial == lootBag.Serial);
        Assert.Contains(moveParsed.ContainerContents0x3C[1], e => e.Serial == lootGold.Serial && e.ParentSerial == innerPouch.Serial);

        Item.ProcessDeltaQueue();
        _session.ClearSendBuffer();

        // Dropping a populated LOCKED box or TRAPPED pouch into Backpack must emit ZERO 0x3C packets and keep trap armed.
        var lockedLoot = _session.TrackItem(new WoodenBox());
        lockedLoot.DropItem(_session.TrackItem(new Gold(55)));
        lockedLoot.Locked = true;

        var trappedLoot = _session.TrackItem(new Pouch());
        trappedLoot.DropItem(_session.TrackItem(new Gold(66)));
        trappedLoot.TrapType = TrapType.PoisonTrap;

        backpack.DropItem(lockedLoot);
        backpack.DropItem(trappedLoot);

        var unsafeParsed = ParseStream(_session.DrainSentBytes(), _session.NetState);
        Assert.Empty(unsafeParsed.ContainerContents0x3C);
        Assert.Equal(0, unsafeParsed.DisplayContainer0x24Count);
        Assert.Equal(TrapType.PoisonTrap, trappedLoot.TrapType);
    }

    [Fact]
    public void LiveMutationsInNeverOpenedNestedSubBag_Emit0x25_0x1D_0x2E_ToRootParent()
    {
        var backpack = SetupPlayerWithBackpack(_session.Player, new Point3D(1440, 1600, 0), Map.Felucca);
        var bagA = _session.TrackItem(new Bag());
        var bagB = _session.TrackItem(new Bag());
        bagA.DropItem(bagB);
        backpack.DropItem(bagA);

        Item.ProcessDeltaQueue();
        _session.ClearSendBuffer();

        ModernProtocolTestHelpers.Negotiate(_session.NetState, ModernClientCaps.Cap_SilentInventorySync);

        // Confirm neither Backpack nor nested sub-bags were ever opened via DisplayTo.
        Assert.Null(backpack.Openers);
        Assert.Null(bagA.Openers);
        Assert.Null(bagB.Openers);

        // 1. Add item to never-opened nested sub-bag -> 0x25 + 0xDC.
        var reagent = _session.TrackItem(new BlackPearl(10));
        bagB.DropItem(reagent);
        Item.ProcessDeltaQueue();

        var addParsed = ParseStream(_session.DrainSentBytes(), _session.NetState);
        Assert.Contains(
            addParsed.ContentUpdates0x25,
            e => e.Serial == reagent.Serial && e.ParentSerial == bagB.Serial && e.Amount == 10
        );
        Assert.Contains(reagent.Serial, addParsed.OplInfos0xDC);

        // 2. Partial Consume (Amount 10 -> 7) -> 0x25 with updated amount.
        reagent.Consume(3);
        Item.ProcessDeltaQueue();

        var updateParsed = ParseStream(_session.DrainSentBytes(), _session.NetState);
        Assert.Contains(
            updateParsed.ContentUpdates0x25,
            e => e.Serial == reagent.Serial && e.ParentSerial == bagB.Serial && e.Amount == 7
        );

        // 3. Move item from closed bagB to closed bagA -> 0x1D + 0x25 with new parent bagA.
        bagA.DropItem(reagent);
        Item.ProcessDeltaQueue();

        var reparentParsed = ParseStream(_session.DrainSentBytes(), _session.NetState);
        Assert.Contains(reagent.Serial, reparentParsed.RemoveEntities0x1D);
        Assert.Contains(
            reparentParsed.ContentUpdates0x25,
            e => e.Serial == reagent.Serial && e.ParentSerial == bagA.Serial && e.Amount == 7
        );

        // 4. Consume to zero -> Delete() emits 0x1D RemoveEntity immediately to rootParent.
        reagent.Consume(7);
        Item.ProcessDeltaQueue();

        var consumeZeroParsed = ParseStream(_session.DrainSentBytes(), _session.NetState);
        Assert.Contains(reagent.Serial, consumeZeroParsed.RemoveEntities0x1D);
        Assert.DoesNotContain(consumeZeroParsed.ContentUpdates0x25, e => e.Serial == reagent.Serial);

        // 5. Direct Delete inside closed nested bagB -> 0x1D RemoveEntity.
        var potion = _session.TrackItem(new HealPotion());
        bagB.DropItem(potion);
        Item.ProcessDeltaQueue();
        _session.ClearSendBuffer();

        potion.Delete();
        var deleteParsed = ParseStream(_session.DrainSentBytes(), _session.NetState);
        Assert.Contains(potion.Serial, deleteParsed.RemoveEntities0x1D);

        // 6. Equip item directly from closed nested bagB -> 0x1D + 0x2E EquipUpdate.
        var dagger = _session.TrackItem(new Dagger { Layer = Layer.OneHanded });
        bagB.DropItem(dagger);
        Item.ProcessDeltaQueue();
        _session.ClearSendBuffer();

        Assert.True(_session.Player.EquipItem(dagger));
        Item.ProcessDeltaQueue();

        var equipParsed = ParseStream(_session.DrainSentBytes(), _session.NetState);
        Assert.Contains(dagger.Serial, equipParsed.RemoveEntities0x1D);
        Assert.Contains(dagger.Serial, equipParsed.EquipUpdates0x2E);

        // 7. Lift item from closed nested bagB succeeds cleanly and emits 0x1D.
        var bandages = _session.TrackItem(new Bandage(5));
        bagB.DropItem(bandages);
        Item.ProcessDeltaQueue();
        _session.ClearSendBuffer();

        _session.Player.Lift(bandages, 5, out var rejected, out _);
        Assert.False(rejected);
        Assert.Equal(bandages, _session.Player.Holding);

        var liftParsed = ParseStream(_session.DrainSentBytes(), _session.NetState);
        Assert.Contains(bandages.Serial, liftParsed.RemoveEntities0x1D);
        _session.Player.Holding = null;

        // 8. Double-click / Use a HealPotion directly inside never-opened nested bagB succeeds cleanly and removes it (0x1D).
        _session.Player.Hits = 50;
        var drinkPotion = _session.TrackItem(new HealPotion());
        bagB.DropItem(drinkPotion);
        Item.ProcessDeltaQueue();
        _session.ClearSendBuffer();

        _session.Player.Use(drinkPotion);
        Item.ProcessDeltaQueue();

        Assert.True(_session.Player.Hits > 50);
        Assert.True(drinkPotion.Deleted);
        var useBytes = _session.DrainSentBytes();
        Assert.True(ContainsRemoveEntity(useBytes, drinkPotion.Serial));
    }

    private static bool ContainsRemoveEntity(byte[] bytes, Serial serial)
    {
        var raw = serial.Value;
        for (var i = 0; i <= bytes.Length - 5; i++)
        {
            if (bytes[i] == 0x1D && BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(i + 1, 4)) == raw)
            {
                return true;
            }
        }

        return false;
    }

    [Fact]
    public void OpInventorySyncRequest_SupportsTargetedAndFullSync_RejectsMalformedAndEnforcesRateLimit()
    {
        var fakeTick = 20_000L;
        ModernProtocolRouter.TickProvider = () => fakeTick;

        var backpack = SetupPlayerWithBackpack(_session.Player, new Point3D(1450, 1600, 0), Map.Felucca);
        var bagA = _session.TrackItem(new Bag());
        var pouchB = _session.TrackItem(new Pouch());
        var topGold = _session.TrackItem(new Gold(11));
        var deepGold = _session.TrackItem(new Gold(22));

        pouchB.DropItem(deepGold);
        bagA.DropItem(pouchB);
        backpack.DropItem(topGold);
        backpack.DropItem(bagA);

        Item.ProcessDeltaQueue();
        _session.ClearSendBuffer();

        ModernProtocolTestHelpers.Negotiate(_session.NetState, ModernClientCaps.Cap_SilentInventorySync);

        // 1. Targeted sync for bagA syncs bagA + pouchB ONLY (not Backpack).
        ModernProtocolTestHelpers.DispatchBody(
            _session.NetState,
            ModernProtocolPackets.OpInventorySync,
            BuildSyncPayload(bagA.Serial)
        );
        var targeted = ParseStream(_session.DrainSentBytes(), _session.NetState);
        Assert.Equal(0, targeted.DisplayContainer0x24Count);
        Assert.Equal(2, targeted.ContainerContents0x3C.Count);
        Assert.Contains(targeted.ContainerContents0x3C[0], e => e.Serial == pouchB.Serial && e.ParentSerial == bagA.Serial);
        Assert.Contains(targeted.ContainerContents0x3C[1], e => e.Serial == deepGold.Serial && e.ParentSerial == pouchB.Serial);

        // 2. Malformed payload lengths (0, 3, 5 bytes) are ignored safely with zero bytes sent.
        fakeTick += 5_000; // refill bucket
        ModernProtocolTestHelpers.DispatchBody(_session.NetState, ModernProtocolPackets.OpInventorySync, ReadOnlySpan<byte>.Empty);
        ModernProtocolTestHelpers.DispatchBody(_session.NetState, ModernProtocolPackets.OpInventorySync, new byte[3]);
        ModernProtocolTestHelpers.DispatchBody(_session.NetState, ModernProtocolPackets.OpInventorySync, new byte[5]);
        Assert.Empty(_session.DrainSentBytes());

        // 3. Per-opcode rate limit: burst 4, refill 2/sec.
        fakeTick += 5_000; // refill to full burst (4)
        var succeeded = 0;
        for (var i = 0; i < 6; i++)
        {
            ModernProtocolTestHelpers.DispatchBody(
                _session.NetState,
                ModernProtocolPackets.OpInventorySync,
                BuildSyncPayload(Serial.Zero)
            );
            var bytes = _session.DrainSentBytes();
            if (bytes.Length > 0)
            {
                var parsed = ParseStream(bytes, _session.NetState);
                Assert.Equal(3, parsed.ContainerContents0x3C.Count);
                Assert.Equal(0, parsed.DisplayContainer0x24Count);
                succeeded++;
            }
        }

        Assert.Equal(ModernProtocolRouter.InventorySyncBurst, succeeded);

        // Advance 500 ms -> 2/sec refills 1 token -> exactly 1 more request succeeds.
        fakeTick += 500;
        ModernProtocolTestHelpers.DispatchBody(
            _session.NetState,
            ModernProtocolPackets.OpInventorySync,
            BuildSyncPayload(Serial.Zero)
        );
        var refilled = ParseStream(_session.DrainSentBytes(), _session.NetState);
        Assert.Equal(3, refilled.ContainerContents0x3C.Count);

        ModernProtocolTestHelpers.DispatchBody(
            _session.NetState,
            ModernProtocolPackets.OpInventorySync,
            BuildSyncPayload(Serial.Zero)
        );
        Assert.Empty(_session.DrainSentBytes());
    }

    [Fact]
    public void DepthAndContainerCountLimits_BoundSilentSyncSafely()
    {
        var backpack = SetupPlayerWithBackpack(_session.Player, new Point3D(1460, 1600, 0), Map.Felucca);

        // Chain of 10 nested bags (depth 1..10) under Backpack (depth 0).
        Container current = backpack;
        var chain = new List<Bag>();
        for (var depth = 1; depth <= ModernInventorySync.MaxDepth + 2; depth++)
        {
            var next = _session.TrackItem(new Bag());
            next.DropItem(_session.TrackItem(new Gold(depth)));
            current.DropItem(next);
            chain.Add(next);
            current = next;
        }

        Item.ProcessDeltaQueue();
        _session.ClearSendBuffer();

        ModernProtocolTestHelpers.Negotiate(
            _session.NetState,
            ModernClientCaps.Cap_SilentInventorySync,
            drainWelcome: false
        );
        var depthParsed = ParseStream(_session.DrainSentBytes(), _session.NetState);

        // Depths 0..MaxDepth inclusive => MaxDepth + 1 containers synced.
        Assert.Equal(ModernInventorySync.MaxDepth + 1, depthParsed.ContainerContents0x3C.Count);

        // Targeting depth 9 (> MaxDepth) directly is rejected.
        var beyondMaxDepthBag = chain[ModernInventorySync.MaxDepth];
        Assert.Equal(0, ModernInventorySync.SyncContainerTreeSilently(_session.NetState, _session.Player, beyondMaxDepthBag));
        Assert.Empty(_session.DrainSentBytes());

        // Test MaxContainersPerSync cap (64) on a second player with 70 sibling bags.
        var wideNs = _session.CreateAttachedNetState(out var widePlayer);
        var wideBackpack = SetupPlayerWithBackpack(widePlayer, new Point3D(1465, 1600, 0), Map.Felucca);
        for (var i = 0; i < ModernInventorySync.MaxContainersPerSync + 10; i++)
        {
            var bag = _session.TrackItem(new Bag());
            bag.DropItem(_session.TrackItem(new Gold(1)));
            wideBackpack.DropItem(bag);
        }

        Item.ProcessDeltaQueue();
        ModernProtocolTestHelpers.ClearSendBuffer(wideNs);

        ModernProtocolTestHelpers.Negotiate(wideNs, ModernClientCaps.Cap_SilentInventorySync, drainWelcome: false);
        var wideParsed = ParseStream(ModernProtocolTestHelpers.DrainSentBytes(wideNs), wideNs);

        Assert.Equal(0, wideParsed.DisplayContainer0x24Count);
        Assert.Equal(ModernInventorySync.MaxContainersPerSync, wideParsed.ContainerContents0x3C.Count);
    }
}
