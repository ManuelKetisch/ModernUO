using System.Collections.Generic;
using ModernUO.CodeGeneratedEvents;
using ModernUO.Serialization;
using Server.Items;
using Server.Mobiles;
using Server.Spells;

namespace Server.Engines.BritanniaEconomy;

[SerializationGenerator(0)]
public sealed partial class BritanniaRewardMoongate : Moongate
{
    private static readonly Dictionary<Serial, Map> _entryFacets = new();

    [SerializableField(0)]
    [SerializedCommandProperty(AccessLevel.GameMaster)]
    [InvalidateProperties]
    private bool _isReturnGate;

    [Constructible]
    public BritanniaRewardMoongate(bool isReturnGate = false)
        : this(
            isReturnGate ? TrinsicPlazaSpawner.TrinsicReturnPoint : TrinsicPlazaSpawner.RewardRoomArrivalPoint,
            Map.Trammel,
            isReturnGate
        )
    {
    }

    [Constructible]
    public BritanniaRewardMoongate(Point3D target, Map targetMap, bool isReturnGate = false)
        : base(target, targetMap, false)
    {
        Hue = BritanniaDollar.DollarHue;
        Dispellable = false;
        _isReturnGate = isReturnGate;
    }

    public override string DefaultName => _isReturnGate
        ? "white moongate to Trinsic Bank"
        : "white moongate to the Britannia Reward Room";

    public override bool ShowFeluccaWarning => false;

    [OnEvent(nameof(PlayerMobile.PlayerDeletedEvent))]
    public static void OnPlayerDeleted(PlayerMobile player)
    {
        if (player != null)
        {
            _entryFacets.Remove(player.Serial);
        }
    }

    public override void GetProperties(IPropertyList list)
    {
        base.GetProperties(list);

        if (_isReturnGate)
        {
            list.Add(1060658, $"{"Destination"}\t{"Trinsic Bank Plaza"}");
        }
        else
        {
            list.Add(1060658, $"{"Destination"}\t{"Britannia Dollar Reward Room"}");
        }
    }

    public override void BeginConfirmation(Mobile from)
    {
        EndConfirmation(from);
    }

    public override void UseGate(Mobile m)
    {
        if (m is not { Deleted: false })
        {
            return;
        }

        if (!_isReturnGate)
        {
            // Entry gate sits at Trinsic Bank: check GateFrom so active anti-portal escorts block leaving via gate.
            if (m.AccessLevel == AccessLevel.Player &&
                !SpellHelper.CheckTravel(m, m.Map, m.Location, TravelCheckType.GateFrom, out var blockMessage))
            {
                blockMessage.SendMessageTo(m);
                return;
            }

            if (m.Map != null && m.Map != Map.Internal)
            {
                _entryFacets[m.Serial] = m.Map;
            }

            base.UseGate(m);
            return;
        }

        // Return gate sits in GreenAcresRegion (which blocks spell travel by design), so skip SpellHelper.CheckTravel
        // and rely on Moongate.UseGate while returning Felucca visitors cleanly to their entry facet.
        var destinationMap = TargetMap ?? Map.Trammel;
        if (_entryFacets.Remove(m.Serial, out var savedFacet) &&
            savedFacet != null && savedFacet != Map.Internal)
        {
            destinationMap = savedFacet;
        }

        if (destinationMap == TargetMap)
        {
            base.UseGate(m);
            return;
        }

        var previousMap = TargetMap;
        try
        {
            TargetMap = destinationMap;
            base.UseGate(m);
        }
        finally
        {
            TargetMap = previousMap;
        }
    }

    internal static void ClearEntryFacetsForTesting()
    {
        _entryFacets.Clear();
    }
}
