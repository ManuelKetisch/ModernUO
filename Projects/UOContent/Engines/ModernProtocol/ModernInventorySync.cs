using System.Buffers;
using System.Collections.Generic;
using Server.Items;
using Server.Network;
using Server.Systems.FeatureFlags;

namespace Server.Engines.ModernProtocol;

/// <summary>
/// Authoritative, zero-gump-popup silent recursive inventory sync for clients negotiating
/// <see cref="ModernClientCaps.Cap_SilentInventorySync"/> (<c>bit 9</c>, <c>0x0B OpInventorySync</c>).
/// Emits standard UO <c>0x3C</c> (<c>ContainerContent</c>) and <c>0xDC</c> OPL revision packets
/// in parent-before-child BFS order without ever sending <c>0x24</c> (<c>DisplayContainer</c>).
/// Stock / non-negotiated clients receive zero extra packets.
/// </summary>
public static class ModernInventorySync
{
    public const int RequestPayloadSize = 4;
    public const int MaxDepth = 8;
    public const int MaxContainersPerSync = 64;

    [CallPriority(12)]
    public static void Configure() => RegisterHandlers();

    internal static void RegisterHandlers()
    {
        ModernProtocolRouter.RegisterHandler(
            ModernProtocolPackets.OpInventorySync,
            ModernClientCaps.Cap_SilentInventorySync,
            HandleSyncRequest
        );

        // Unregister before adding so repeated registrations in isolated test scopes never duplicate callbacks.
        ModernProtocolRouter.UnregisterNegotiatedHandler(ModernClientCaps.Cap_SilentInventorySync, OnNegotiated);
        ModernProtocolRouter.RegisterNegotiatedHandler(ModernClientCaps.Cap_SilentInventorySync, OnNegotiated);

        Container.SubContainerAddedHandler = OnSubContainerAdded;
    }

    /// <summary>
    /// Reads an exact 4-byte big-endian <c>0x0B OpInventorySync</c> payload (<c>u32 containerSerial</c>)
    /// positioned immediately after the opcode byte. Rejects truncated or trailing-byte payloads.
    /// </summary>
    public static bool TryReadSyncRequest(ref SpanReader reader, out Serial containerSerial)
    {
        if (reader.Remaining != RequestPayloadSize)
        {
            containerSerial = Serial.Zero;
            return false;
        }

        containerSerial = (Serial)reader.ReadUInt32();
        return true;
    }

    /// <summary>
    /// Checks whether a single container node is safe and eligible for silent inventory syncing.
    /// Rejects locked containers, trapped containers (without triggering traps), invisible containers,
    /// special non-bag containers (such as <see cref="FishBowl"/>, <see cref="PlagueBeastBackpack"/>,
    /// <see cref="BaseBoard"/>, <see cref="BankBox"/>, <see cref="Corpse"/>, <see cref="SecureTradeContainer"/>),
    /// and feature-flag-blocked container types.
    /// </summary>
    public static bool IsEligibleContainer(Mobile m, Container cont)
    {
        if (m == null || m.Deleted || cont == null || cont.Deleted)
        {
            return false;
        }

        if (!m.CanSee(cont) || !cont.DisplaysContent)
        {
            return false;
        }

        if (cont is not (BaseContainer or BaseQuiver))
        {
            return false;
        }

        if (cont is FishBowl or PlagueBeastBackpack)
        {
            return false;
        }

        if (cont is LockableContainer { Locked: true })
        {
            return false;
        }

        if (cont is TrappableContainer { TrapType: not TrapType.None })
        {
            return false;
        }

        if (m.AccessLevel < FeatureFlagSettings.RequiredAccessLevel
            && FeatureFlagManager.IsItemUseBlocked(cont.GetType(), out _))
        {
            return false;
        }

        return true;
    }

    /// <summary>
    /// Verifies that <paramref name="target"/> is either <paramref name="m"/>'s <see cref="Mobile.Backpack"/>
    /// or a descendant strictly inside it within <see cref="MaxDepth"/>, and that every container along the
    /// ancestor chain up to and including <see cref="Mobile.Backpack"/> passes <see cref="IsEligibleContainer"/>.
    /// </summary>
    public static bool TryGetDepthInBackpack(Mobile m, Container target, out int depth)
    {
        depth = 0;

        if (m == null || m.Deleted || target == null || target.Deleted)
        {
            return false;
        }

        if (m.Backpack is not { Deleted: false } backpack)
        {
            return false;
        }

        var current = target;
        var steps = 0;

        while (true)
        {
            if (!IsEligibleContainer(m, current))
            {
                return false;
            }

            if (current == backpack)
            {
                depth = steps;
                return true;
            }

            if (steps >= MaxDepth || current.Parent is not Container parentCont)
            {
                return false;
            }

            current = parentCont;
            steps++;
        }
    }

    /// <summary>
    /// Silently syncs <paramref name="m"/>'s <see cref="Mobile.Backpack"/> and all eligible nested sub-bags
    /// to <paramref name="ns"/> using <c>0x3C</c> + <c>0xDC</c> only (zero <c>0x24</c>).
    /// Returns the number of containers synced, or <c>0</c> if the session does not negotiate
    /// <see cref="ModernClientCaps.Cap_SilentInventorySync"/>.
    /// </summary>
    public static int SyncPlayerInventorySilently(NetState ns, Mobile m)
    {
        if (ns == null || ns.CannotSendPackets() || m is not { Deleted: false, Backpack: { Deleted: false } backpack })
        {
            return 0;
        }

        return SyncContainerTreeSilently(ns, m, backpack);
    }

    /// <summary>
    /// Silently syncs <paramref name="root"/> and its eligible nested sub-bags in breadth-first
    /// (parent-before-child) order to <paramref name="ns"/>, strictly gated on
    /// <see cref="ModernClientCaps.Cap_SilentInventorySync"/> and backpack ownership/eligibility.
    /// </summary>
    public static int SyncContainerTreeSilently(NetState ns, Mobile m, Container root)
    {
        if (ns == null || ns.CannotSendPackets() || !ModernProtocolRouter.Enabled)
        {
            return 0;
        }

        if (!ModernProtocolRouter.HasCap(ns, ModernClientCaps.Cap_SilentInventorySync))
        {
            return 0;
        }

        if (!TryGetDepthInBackpack(m, root, out var startDepth))
        {
            return 0;
        }

        return SyncContainerTreeSilentlyCore(ns, m, root, startDepth, sendRootOpl: true);
    }

    private static int SyncContainerTreeSilentlyCore(
        NetState ns,
        Mobile m,
        Container root,
        int startDepth,
        bool sendRootOpl
    )
    {
        var queue = new Queue<(Container Cont, int Depth)>();
        var visited = new HashSet<Serial> { root.Serial };
        queue.Enqueue((root, startDepth));

        var syncedCount = 0;

        while (queue.Count > 0 && syncedCount < MaxContainersPerSync)
        {
            if (ns.CannotSendPackets())
            {
                break;
            }

            var (cont, depth) = queue.Dequeue();
            if (cont.Deleted || !IsEligibleContainer(m, cont))
            {
                continue;
            }

            // Send 0x3C ContainerContent ONLY — never 0x24 DisplayContainer (zero classic bag gumps).
            cont.SendContentTo(ns);

            if (sendRootOpl && syncedCount == 0)
            {
                cont.SendOPLPacketTo(ns);
            }

            syncedCount++;

            var items = cont.Items;
            for (var i = 0; i < items.Count; ++i)
            {
                var child = items[i];
                if (child == null || child.Deleted || !m.CanSee(child))
                {
                    continue;
                }

                child.SendOPLPacketTo(ns);

                if (child is Container childCont
                    && depth < MaxDepth
                    && visited.Count < MaxContainersPerSync
                    && IsEligibleContainer(m, childCont)
                    && visited.Add(childCont.Serial))
                {
                    queue.Enqueue((childCont, depth + 1));
                }
            }
        }

        return syncedCount;
    }

    private static void OnNegotiated(NetState ns, ModernClientCaps caps)
    {
        _ = caps;

        if (ns == null || ns.CannotSendPackets() || ns.Mobile is not { Deleted: false } m)
        {
            return;
        }

        SyncPlayerInventorySilently(ns, m);
    }

    private static void HandleSyncRequest(NetState ns, ModernClientCaps caps, SpanReader reader)
    {
        _ = caps;

        if (ns == null || ns.CannotSendPackets() || ns.Mobile is not { Deleted: false } m)
        {
            return;
        }

        if (!TryReadSyncRequest(ref reader, out var containerSerial))
        {
            return;
        }

        if (containerSerial == Serial.Zero)
        {
            SyncPlayerInventorySilently(ns, m);
            return;
        }

        if (World.FindItem(containerSerial) is Container target)
        {
            SyncContainerTreeSilently(ns, m, target);
        }
    }

    private static void OnSubContainerAdded(Container parent, Container added)
    {
        if (World.Loading
            || !ModernProtocolRouter.Enabled
            || parent == null
            || added == null
            || parent.Deleted
            || added.Deleted
            || added.Items.Count == 0)
        {
            return;
        }

        if (parent.RootParent is not Mobile { Deleted: false, NetState: { } ns } m)
        {
            return;
        }

        if (ns.CannotSendPackets() || !ModernProtocolRouter.HasCap(ns, ModernClientCaps.Cap_SilentInventorySync))
        {
            return;
        }

        if (!TryGetDepthInBackpack(m, added, out var addedDepth))
        {
            return;
        }

        // Guarantee the client knows the container exists inside its parent (0x25 + 0xDC)
        // BEFORE receiving 0x3C for the container's children.
        ns.SendContainerContentUpdate(added);
        added.SendOPLPacketTo(ns);

        SyncContainerTreeSilentlyCore(ns, m, added, addedDepth, sendRootOpl: false);
    }
}
