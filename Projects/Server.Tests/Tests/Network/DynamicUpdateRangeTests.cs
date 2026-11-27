using System;
using System.Buffers.Binary;
using Server.Items;
using Server.Network;
using Xunit;

namespace Server.Tests.Network;

[Collection("Sequential Server Tests")]
public sealed class DynamicUpdateRangeTests : IDisposable
{
    private readonly EntityCleanup _cleanup = new();
    private readonly int _savedGlobalUpdateRange;
    private readonly int _savedGlobalMaxUpdateRange;
    private readonly int _savedGlobalMaxViewRange;

    public DynamicUpdateRangeTests()
    {
        _savedGlobalUpdateRange = Core.GlobalUpdateRange;
        _savedGlobalMaxUpdateRange = Core.GlobalMaxUpdateRange;
        _savedGlobalMaxViewRange = Core.GlobalMaxViewRange;

        Core.GlobalUpdateRange = 18;
        Core.GlobalMaxUpdateRange = 24;
        Core.GlobalMaxViewRange = Core.MaxClientViewRangeCap;
    }

    public void Dispose()
    {
        _cleanup.Dispose();
        Core.GlobalUpdateRange = _savedGlobalUpdateRange;
        Core.GlobalMaxUpdateRange = _savedGlobalMaxUpdateRange;
        Core.GlobalMaxViewRange = _savedGlobalMaxViewRange;
    }

    private static byte[] DrainSendBuffer(NetState ns)
    {
        var span = ns.SendBuffer.GetReadSpan();
        if (span.Length == 0)
        {
            return [];
        }

        var copy = span.ToArray();
        ns.SendBuffer.CommitRead(span.Length);
        return copy;
    }

    private static void ClearSendBuffer(NetState ns)
    {
        var len = ns.SendBuffer.GetReadSpan().Length;
        if (len > 0)
        {
            ns.SendBuffer.CommitRead(len);
        }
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

    private static bool ContainsMobileIncoming(byte[] bytes, Serial serial)
    {
        var raw = serial.Value;
        for (var i = 0; i <= bytes.Length - 7; i++)
        {
            if (bytes[i] == 0x78 && BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(i + 3, 4)) == raw)
            {
                return true;
            }
        }

        return false;
    }

    private static bool ContainsMobileMoving(byte[] bytes, Serial serial)
    {
        var raw = serial.Value;
        for (var i = 0; i <= bytes.Length - 5; i++)
        {
            if (bytes[i] == 0x77 && BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(i + 1, 4)) == raw)
            {
                return true;
            }
        }

        return false;
    }

    private static bool ContainsWorldItem(byte[] bytes, Serial serial) => CountWorldItemPackets(bytes, serial) > 0;

    private static int CountWorldItemPackets(byte[] bytes, Serial serial)
    {
        var count = 0;
        var masked = serial.Value & 0x7FFFFFFFu;
        for (var i = 0; i <= bytes.Length - 7; i++)
        {
            if (bytes[i] == 0x1A &&
                (BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(i + 3, 4)) & 0x7FFFFFFFu) == masked)
            {
                count++;
            }
        }

        for (var i = 0; i <= bytes.Length - 8; i++)
        {
            if (bytes[i] == 0xF3 && BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(i + 4, 4)) == serial.Value)
            {
                count++;
            }
        }

        return count;
    }

    private NetState AttachClient(Mobile m, int maxViewRange, int viewRange)
    {
        var ns = PacketTestUtilities.CreateTestNetState();
        ns.Mobile = m;
        m.NetState = ns;
        ns.MaxViewRange = maxViewRange;
        ns.ViewRange = viewRange;
        return ns;
    }

    private static void DetachClient(Mobile m, NetState ns)
    {
        if (m != null && m.NetState == ns)
        {
            m.NetState = null;
        }

        if (ns != null)
        {
            ns.Mobile = null;
            ns.Dispose();
        }
    }

    private sealed class MovementTrackingMobile : Mobile
    {
        public int MovementNotifications { get; private set; }

        public MovementTrackingMobile()
        {
            Player = true;
            Body = 0x190;
        }

        public override void OnMovement(Mobile m, Point3D oldLocation)
        {
            base.OnMovement(m, oldLocation);
            MovementNotifications++;
        }
    }

    private sealed class TestMobile : Mobile
    {
        public TestMobile(bool isPlayer = false)
        {
            Player = isPlayer;
            Body = 0x190;
        }
    }

    private sealed class TestItem : Item
    {
        public TestItem() : base(0x0EED)
        {
        }
    }

    private sealed class Test24TileMulti : BaseMulti
    {
        public Test24TileMulti() : base(0x1)
        {
        }

        public override MultiComponentList Components => MultiComponentList.Empty;

        public override int GetMaxUpdateRange() => 24;

        public override int GetUpdateRange(Mobile m) => 24;
    }

    [Fact]
    public void GameplayUpdateRangeInvariants_RemainUnchanged()
    {
        Assert.Equal(18, Core.GlobalUpdateRange);
        Assert.Equal(24, Core.GlobalMaxUpdateRange);
        Assert.Equal(28, Core.GlobalMaxViewRange);

        Assert.True(Utility.InUpdateRange(new Point3D(100, 100, 0), new Point3D(118, 100, 0)));
        Assert.False(Utility.InUpdateRange(new Point3D(100, 100, 0), new Point3D(119, 100, 0)));

        var stockObserver = _cleanup.Track(new TestMobile(true));
        var modernObserver = _cleanup.Track(new TestMobile(true));
        var stockNs = AttachClient(stockObserver, 18, 18);
        var modernNs = AttachClient(modernObserver, 28, 28);

        try
        {
            var item = _cleanup.Track(new TestItem());
            Assert.Equal(18, item.GetMaxUpdateRange());
            Assert.Equal(18, item.GetUpdateRange(stockObserver));
            Assert.Equal(18, item.GetUpdateRange(modernObserver));
            Assert.Equal(28, item.GetMaxViewRange());
            Assert.Equal(18, item.GetViewRange(stockObserver));
            Assert.Equal(28, item.GetViewRange(modernObserver));

            var multi = _cleanup.Track(new TestMulti());
            Assert.Equal(22, multi.GetMaxUpdateRange());
            Assert.Equal(22, multi.GetUpdateRange(stockObserver));
            Assert.Equal(22, multi.GetUpdateRange(modernObserver));
            Assert.Equal(28, multi.GetMaxViewRange());
            Assert.Equal(22, multi.GetViewRange(stockObserver));
            Assert.Equal(28, multi.GetViewRange(modernObserver));
        }
        finally
        {
            DetachClient(stockObserver, stockNs);
            DetachClient(modernObserver, modernNs);
        }
    }

    [Fact]
    public void NetStateViewRange_ClampsStockAndNegotiatedRanges()
    {
        var player = _cleanup.Track(new TestMobile(true));
        var ns = AttachClient(player, 18, 18);

        try
        {
            Assert.Equal(18, ns.MaxViewRange);
            Assert.Equal(18, ns.ViewRange);

            // Stock client stays clamped to [5..18].
            ns.ViewRange = 28;
            Assert.Equal(18, ns.ViewRange);

            ns.ViewRange = 2;
            Assert.Equal(5, ns.ViewRange);

            ns.ViewRange = 14;
            Assert.Equal(14, ns.ViewRange);

            // Negotiated client elevates ceiling up to Core.GlobalMaxViewRange (28).
            ns.MaxViewRange = 40;
            Assert.Equal(28, ns.MaxViewRange);

            ns.ViewRange = 26;
            Assert.Equal(26, ns.ViewRange);

            ns.ViewRange = 30;
            Assert.Equal(28, ns.ViewRange);

            // Shrinking MaxViewRange immediately clamps ViewRange down.
            ns.MaxViewRange = 18;
            Assert.Equal(18, ns.MaxViewRange);
            Assert.Equal(18, ns.ViewRange);

            ns.MaxViewRange = 26;
            ns.ViewRange = 26;
            ns.ResetViewRange();
            Assert.Equal(18, ns.MaxViewRange);
            Assert.Equal(18, ns.ViewRange);
        }
        finally
        {
            DetachClient(player, ns);
        }
    }

    [Fact]
    public void MobileSetLocation_ClientBranch_HandlesAsymmetric18And28ObserversAnd28To29Removal()
    {
        var map = Map.Felucca;
        var origin = new Point3D(1000, 1000, 0);

        var stockObserver = _cleanup.Track(new TestMobile(true));
        var modernObserver = _cleanup.Track(new TestMobile(true));
        var mover = _cleanup.Track(new TestMobile(true));

        stockObserver.MoveToWorld(origin, map);
        modernObserver.MoveToWorld(origin, map);
        mover.MoveToWorld(new Point3D(1029, 1000, 0), map);

        var stockNs = AttachClient(stockObserver, 18, 18);
        var modernNs = AttachClient(modernObserver, 28, 28);
        var moverNs = AttachClient(mover, 18, 18);

        try
        {
            ClearSendBuffer(stockNs);
            ClearSendBuffer(modernNs);
            ClearSendBuffer(moverNs);

            // 18-range mover enters 28-range observer's outer ring (29 -> 28).
            mover.SetLocation(new Point3D(1028, 1000, 0), false);

            var modernBytes = DrainSendBuffer(modernNs);
            var stockBytes = DrainSendBuffer(stockNs);
            var moverBytes = DrainSendBuffer(moverNs);

            Assert.True(ContainsMobileIncoming(modernBytes, mover.Serial));
            Assert.Empty(stockBytes);
            Assert.Empty(moverBytes);

            // 18-range mover steps out of 28-range observer's view (28 -> 29).
            mover.SetLocation(new Point3D(1029, 1000, 0), false);

            modernBytes = DrainSendBuffer(modernNs);
            stockBytes = DrainSendBuffer(stockNs);
            moverBytes = DrainSendBuffer(moverNs);

            Assert.True(ContainsRemoveEntity(modernBytes, mover.Serial));
            Assert.Empty(stockBytes);
            Assert.Empty(moverBytes);

            // Asymmetric reverse: elevate mover to 28 and step 29 -> 28 toward stock (18) observer.
            moverNs.MaxViewRange = 28;
            moverNs.ViewRange = 28;
            mover.SetLocation(new Point3D(1028, 1000, 0), false);

            moverBytes = DrainSendBuffer(moverNs);
            stockBytes = DrainSendBuffer(stockNs);

            Assert.True(ContainsMobileIncoming(moverBytes, stockObserver.Serial));
            Assert.Empty(stockBytes);

            // Step to 19 then 18: stock observer gets Incoming at 18, mover does not get duplicate Incoming.
            mover.SetLocation(new Point3D(1019, 1000, 0), false);
            ClearSendBuffer(stockNs);
            ClearSendBuffer(moverNs);
            ClearSendBuffer(modernNs);

            mover.SetLocation(new Point3D(1018, 1000, 0), false);
            stockBytes = DrainSendBuffer(stockNs);
            moverBytes = DrainSendBuffer(moverNs);

            Assert.True(ContainsMobileIncoming(stockBytes, mover.Serial));
            Assert.False(ContainsMobileIncoming(moverBytes, stockObserver.Serial));
        }
        finally
        {
            DetachClient(stockObserver, stockNs);
            DetachClient(modernObserver, modernNs);
            DetachClient(mover, moverNs);
        }
    }

    [Fact]
    public void MobileSetLocation_NpcBranch_StreamsTo28ObserverAndRemovesAt29()
    {
        var map = Map.Felucca;
        var origin = new Point3D(1200, 1200, 0);

        var stockObserver = _cleanup.Track(new TestMobile(true));
        var modernObserver = _cleanup.Track(new TestMobile(true));
        var npc = _cleanup.Track(new TestMobile(false));

        stockObserver.MoveToWorld(origin, map);
        modernObserver.MoveToWorld(origin, map);
        npc.MoveToWorld(new Point3D(1229, 1200, 0), map);

        var stockNs = AttachClient(stockObserver, 18, 18);
        var modernNs = AttachClient(modernObserver, 28, 28);

        try
        {
            ClearSendBuffer(stockNs);
            ClearSendBuffer(modernNs);

            // NPC enters 28-range observer (29 -> 28).
            npc.SetLocation(new Point3D(1228, 1200, 0), false);
            Assert.True(ContainsMobileIncoming(DrainSendBuffer(modernNs), npc.Serial));
            Assert.Empty(DrainSendBuffer(stockNs));

            // NPC leaves 28-range observer (28 -> 29).
            npc.SetLocation(new Point3D(1229, 1200, 0), false);
            Assert.True(ContainsRemoveEntity(DrainSendBuffer(modernNs), npc.Serial));
            Assert.Empty(DrainSendBuffer(stockNs));

            // NPC moves from 19 -> 18: stock observer gets Incoming, 28-range observer gets no duplicate Incoming.
            npc.SetLocation(new Point3D(1219, 1200, 0), false);
            ClearSendBuffer(stockNs);
            ClearSendBuffer(modernNs);

            npc.SetLocation(new Point3D(1218, 1200, 0), false);
            Assert.True(ContainsMobileIncoming(DrainSendBuffer(stockNs), npc.Serial));
            Assert.False(ContainsMobileIncoming(DrainSendBuffer(modernNs), npc.Serial));
        }
        finally
        {
            DetachClient(stockObserver, stockNs);
            DetachClient(modernObserver, modernNs);
        }
    }

    [Fact]
    public void MobileMove_DecouplesGameplayMoveQueueFromVisual0x77MoveClientQueue()
    {
        var map = Map.Felucca;
        var origin = new Point3D(1400, 1400, 0);

        var modernFarObserver = _cleanup.Track(new MovementTrackingMobile());
        var stockFarObserver = _cleanup.Track(new MovementTrackingMobile());
        var nearGameplayMobile = _cleanup.Track(new MovementTrackingMobile());
        var npc = _cleanup.Track(new TestMobile(false));

        modernFarObserver.MoveToWorld(origin, map);
        stockFarObserver.MoveToWorld(origin, map);
        nearGameplayMobile.MoveToWorld(new Point3D(1405, 1400, 0), map);
        npc.MoveToWorld(new Point3D(1425, 1400, 0), map);

        var modernNs = AttachClient(modernFarObserver, 28, 28);
        var stockNs = AttachClient(stockFarObserver, 18, 18);

        try
        {
            ClearSendBuffer(modernNs);
            ClearSendBuffer(stockNs);

            // Move NPC one step south at X=1425 (distance 25 from origin > GlobalMaxUpdateRange 24, <= ViewRange 28;
            // distance 20 from nearGameplayMobile <= GlobalMaxUpdateRange 24).
            var moved = npc.Move(Direction.South);
            Assert.True(moved);

            // Visual 0x77 reaches 28-range observer at distance 25, NOT stock 18-range observer.
            Assert.True(ContainsMobileMoving(DrainSendBuffer(modernNs), npc.Serial));
            Assert.Empty(DrainSendBuffer(stockNs));

            // Gameplay OnMovement stayed invariant on Core.GlobalMaxUpdateRange (24).
            Assert.Equal(0, modernFarObserver.MovementNotifications);
            Assert.Equal(0, stockFarObserver.MovementNotifications);
            Assert.Equal(1, nearGameplayMobile.MovementNotifications);
        }
        finally
        {
            DetachClient(modernFarObserver, modernNs);
            DetachClient(stockFarObserver, stockNs);
        }
    }

    [Fact]
    public void ItemStreamingRemovalAndIsSentTo_HonorPerClientViewRange()
    {
        var map = Map.Felucca;
        var origin = new Point3D(1600, 1600, 0);

        var stockObserver = _cleanup.Track(new TestMobile(true));
        var modernObserver = _cleanup.Track(new TestMobile(true));
        stockObserver.MoveToWorld(origin, map);
        modernObserver.MoveToWorld(origin, map);

        var stockNs = AttachClient(stockObserver, 18, 18);
        var modernNs = AttachClient(modernObserver, 28, 28);

        try
        {
            ClearSendBuffer(stockNs);
            ClearSendBuffer(modernNs);

            var item = _cleanup.Track(new TestItem());
            item.MoveToWorld(new Point3D(1626, 1600, 0), map);

            Assert.True(ContainsWorldItem(DrainSendBuffer(modernNs), item.Serial));
            Assert.Empty(DrainSendBuffer(stockNs));
            Assert.True(item.IsSentTo(modernObserver));
            Assert.False(item.IsSentTo(stockObserver));

            // Move item out of 28-range view (26 -> 29).
            item.Location = new Point3D(1629, 1600, 0);
            Assert.True(ContainsRemoveEntity(DrainSendBuffer(modernNs), item.Serial));
            Assert.Empty(DrainSendBuffer(stockNs));

            // Move back into range 26 and delete.
            item.Location = new Point3D(1626, 1600, 0);
            ClearSendBuffer(modernNs);
            ClearSendBuffer(stockNs);

            item.Delete();
            Assert.True(ContainsRemoveEntity(DrainSendBuffer(modernNs), item.Serial));
            Assert.Empty(DrainSendBuffer(stockNs));
        }
        finally
        {
            DetachClient(stockObserver, stockNs);
            DetachClient(modernObserver, modernNs);
        }
    }

    [Fact]
    public void SendEverything_ClearScreen_ExpandAndContract_StreamAndPruneOuterRing()
    {
        var map = Map.Felucca;
        var origin = new Point3D(1800, 1800, 0);

        var observer = _cleanup.Track(new TestMobile(true));
        var innerNpc = _cleanup.Track(new TestMobile(false));
        var outerNpc = _cleanup.Track(new TestMobile(false));
        var outerItem = _cleanup.Track(new TestItem());
        var outerMulti = _cleanup.Track(new TestMulti());

        observer.MoveToWorld(origin, map);
        innerNpc.MoveToWorld(new Point3D(1810, 1800, 0), map);
        outerNpc.MoveToWorld(new Point3D(1825, 1800, 0), map);
        outerItem.MoveToWorld(new Point3D(1826, 1800, 0), map);
        outerMulti.MoveToWorld(new Point3D(1826, 1805, 0), map);

        var ns = AttachClient(observer, 28, 18);

        try
        {
            ClearSendBuffer(ns);

            // Expand view range 18 -> 26: sends outer ring without duplicating inner NPC.
            ns.ViewRange = 26;
            observer.SendViewRangeExpansion(18, 26);

            var expandBytes = DrainSendBuffer(ns);
            Assert.True(ContainsMobileIncoming(expandBytes, outerNpc.Serial));
            Assert.True(ContainsWorldItem(expandBytes, outerItem.Serial));
            Assert.Equal(1, CountWorldItemPackets(expandBytes, outerMulti.Serial));
            Assert.False(ContainsMobileIncoming(expandBytes, innerNpc.Serial));

            // Contract view range 26 -> 18: removes outer ring without touching inner NPC.
            ns.ViewRange = 18;
            observer.SendViewRangeContraction(26, 18);

            var contractBytes = DrainSendBuffer(ns);
            Assert.True(ContainsRemoveEntity(contractBytes, outerNpc.Serial));
            Assert.True(ContainsRemoveEntity(contractBytes, outerItem.Serial));
            Assert.False(ContainsRemoveEntity(contractBytes, innerNpc.Serial));

            // SendEverything and ClearScreen cover full ViewRange = 28.
            ns.ViewRange = 28;
            observer.SendEverything();
            var allBytes = DrainSendBuffer(ns);
            Assert.True(ContainsMobileIncoming(allBytes, innerNpc.Serial));
            Assert.True(ContainsMobileIncoming(allBytes, outerNpc.Serial));
            Assert.True(ContainsWorldItem(allBytes, outerItem.Serial));
            Assert.True(ContainsWorldItem(allBytes, outerMulti.Serial));

            observer.ClearScreen();
            var clearBytes = DrainSendBuffer(ns);
            Assert.True(ContainsRemoveEntity(clearBytes, innerNpc.Serial));
            Assert.True(ContainsRemoveEntity(clearBytes, outerNpc.Serial));
            Assert.True(ContainsRemoveEntity(clearBytes, outerItem.Serial));
        }
        finally
        {
            DetachClient(observer, ns);
        }
    }

    [Fact]
    public void MobileStreamingSites_ProcessDelta_Hidden_Animate_Incoming_Remove_HonorViewRange()
    {
        var map = Map.Felucca;
        var origin = new Point3D(2000, 2000, 0);

        var stockObserver = _cleanup.Track(new TestMobile(true));
        var modernObserver = _cleanup.Track(new TestMobile(true));
        var npc = _cleanup.Track(new TestMobile(false));

        stockObserver.MoveToWorld(origin, map);
        modernObserver.MoveToWorld(origin, map);
        npc.MoveToWorld(new Point3D(2025, 2000, 0), map);

        var stockNs = AttachClient(stockObserver, 18, 18);
        var modernNs = AttachClient(modernObserver, 28, 28);

        try
        {
            ClearSendBuffer(stockNs);
            ClearSendBuffer(modernNs);

            // SendIncomingPacket
            npc.SendIncomingPacket();
            Assert.True(ContainsMobileIncoming(DrainSendBuffer(modernNs), npc.Serial));
            Assert.Empty(DrainSendBuffer(stockNs));

            // ProcessDelta (direction/hue change)
            npc.Delta(MobileDelta.Direction);
            npc.ProcessDelta();
            Assert.True(ContainsMobileMoving(DrainSendBuffer(modernNs), npc.Serial));
            Assert.Empty(DrainSendBuffer(stockNs));

            // Animate
            npc.Animate(12, 5, 1, true, false, 0);
            Assert.NotEmpty(DrainSendBuffer(modernNs));
            Assert.Empty(DrainSendBuffer(stockNs));

            // OnHiddenChanged (hide -> remove; unhide -> incoming)
            npc.Hidden = true;
            Assert.True(ContainsRemoveEntity(DrainSendBuffer(modernNs), npc.Serial));
            Assert.Empty(DrainSendBuffer(stockNs));

            npc.Hidden = false;
            Assert.True(ContainsMobileIncoming(DrainSendBuffer(modernNs), npc.Serial));
            Assert.Empty(DrainSendBuffer(stockNs));

            // SendRemovePacket
            npc.SendRemovePacket();
            Assert.True(ContainsRemoveEntity(DrainSendBuffer(modernNs), npc.Serial));
            Assert.Empty(DrainSendBuffer(stockNs));
        }
        finally
        {
            DetachClient(stockObserver, stockNs);
            DetachClient(modernObserver, modernNs);
        }
    }

    [Fact]
    public void ViewRangeShrinkAndReentry_18To10To18_PrunesAndResendsItemsAndMobiles()
    {
        var map = Map.Felucca;
        var origin = new Point3D(2200, 2200, 0);

        var observer = _cleanup.Track(new TestMobile(true));
        var midNpc = _cleanup.Track(new TestMobile(false));
        var midItem = _cleanup.Track(new TestItem());

        observer.MoveToWorld(origin, map);
        midNpc.MoveToWorld(new Point3D(2214, 2200, 0), map);
        midItem.MoveToWorld(new Point3D(2214, 2200, 0), map);

        var ns = AttachClient(observer, 18, 18);

        try
        {
            ClearSendBuffer(ns);

            // Contract 18 -> 10: ground item and mobile at distance 14 are both removed.
            ns.ViewRange = 10;
            Assert.Equal(10, midItem.GetViewRange(observer));
            observer.SendViewRangeContraction(18, 10);

            var contractBytes = DrainSendBuffer(ns);
            Assert.True(ContainsRemoveEntity(contractBytes, midNpc.Serial));
            Assert.True(ContainsRemoveEntity(contractBytes, midItem.Serial));
            Assert.False(midItem.IsSentTo(observer));

            // Walk closer (distance 14 -> 10) while ViewRange == 10: both mobile and item re-enter cleanly.
            observer.SetLocation(new Point3D(2204, 2200, 0), false);
            var walkInBytes = DrainSendBuffer(ns);
            Assert.True(ContainsMobileIncoming(walkInBytes, midNpc.Serial));
            Assert.True(ContainsWorldItem(walkInBytes, midItem.Serial));
            Assert.True(midItem.IsSentTo(observer));

            // Step back to origin (distance 14) and expand 10 -> 18: both re-enter cleanly.
            observer.SetLocation(origin, false);
            ClearSendBuffer(ns);

            ns.ViewRange = 18;
            observer.SendViewRangeExpansion(10, 18);
            var reexpandBytes = DrainSendBuffer(ns);
            Assert.True(ContainsMobileIncoming(reexpandBytes, midNpc.Serial));
            Assert.True(ContainsWorldItem(reexpandBytes, midItem.Serial));
        }
        finally
        {
            DetachClient(observer, ns);
        }
    }

    [Fact]
    public void Custom24TileMulti_Preserves24TileVisibilityOnStockAndRollbackClients()
    {
        var map = Map.Felucca;
        var origin = new Point3D(2400, 2400, 0);

        var stockObserver = _cleanup.Track(new TestMobile(true));
        var modernObserver = _cleanup.Track(new TestMobile(true));
        stockObserver.MoveToWorld(origin, map);
        modernObserver.MoveToWorld(origin, map);

        var stockNs = AttachClient(stockObserver, 18, 18);
        var modernNs = AttachClient(modernObserver, 28, 28);

        try
        {
            var customMulti = _cleanup.Track(new Test24TileMulti());

            // Modern 28-tile ceiling still overrides above 24; stock 18-tile keeps 24-tile multi range.
            Assert.Equal(24, customMulti.GetMaxUpdateRange());
            Assert.Equal(24, customMulti.GetUpdateRange(stockObserver));
            Assert.Equal(28, customMulti.GetMaxViewRange());
            Assert.Equal(24, customMulti.GetViewRange(stockObserver));
            Assert.Equal(28, customMulti.GetViewRange(modernObserver));

            // Rollback ceiling (network.maxClientViewRange = 18) must still preserve 24-tile custom multi range.
            Core.GlobalMaxViewRange = 18;
            Assert.Equal(24, customMulti.GetMaxViewRange());
            Assert.Equal(24, customMulti.GetViewRange(stockObserver));

            ClearSendBuffer(stockNs);
            customMulti.MoveToWorld(new Point3D(2424, 2400, 0), map);
            Assert.True(ContainsWorldItem(DrainSendBuffer(stockNs), customMulti.Serial));
            Assert.True(customMulti.IsSentTo(stockObserver));

            // Stepping from 24 -> 25 removes the custom multi from the stock client.
            customMulti.Location = new Point3D(2425, 2400, 0);
            Assert.True(ContainsRemoveEntity(DrainSendBuffer(stockNs), customMulti.Serial));
            Assert.False(customMulti.IsSentTo(stockObserver));
        }
        finally
        {
            DetachClient(stockObserver, stockNs);
            DetachClient(modernObserver, modernNs);
        }
    }
}
