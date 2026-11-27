using ModernUO.Serialization;
using Server.Items;

namespace Server.Engines.AccountStash;

/// <summary>
/// Standard <see cref="BaseContainer"/> living inside a player's <see cref="BankBox"/> to back a
/// Path of Exile 2-style organizational stash tab. Stock clients see a regular named bag inside the
/// bank box; all item moves remain on stock UO <c>0x07</c>/<c>0x08</c>/<c>0x3C</c> and canonical
/// <see cref="Container.TryDropItem"/>.
/// </summary>
[SerializationGenerator(0)]
public partial class BankTabBag : BaseContainer
{
    [SerializableField(0)]
    [SerializedCommandProperty(AccessLevel.GameMaster)]
    private Mobile _owner;

    [Constructible]
    public BankTabBag() : base(BankTabMetadata.DefaultIconGraphic)
    {
        Movable = false;
    }

    public BankTabBag(Mobile owner, string tabName, int hue = 0)
        : base(BankTabMetadata.DefaultIconGraphic)
    {
        Owner = owner;
        Name = tabName;
        Hue = hue & 0x3FFF;
        Movable = false;
    }

    public override int DefaultGumpID => 0x3D;

    public override int DefaultDropSound => 0x48;

    public override double DefaultWeight => 0.0;

    public override int LabelNumber => 1023702; // bag

    public override void OnAfterDelete()
    {
        BankTabMetadata.NotifyBagDeleted(this);
        _owner = null;
        base.OnAfterDelete();
    }
}
