using System;
using Server;
using Server.Items;
using Server.Mobiles;
using Server.Spells;
using Server.Spells.Druid;
using Server.Tests;
using Xunit;

namespace UOContent.Tests.Spells;

[Collection("Sequential UOContent Tests")]
public sealed class DruidSpellTests : IDisposable
{
    private readonly MobileTestHarness _world = new();

    public DruidSpellTests()
    {
        if (SpellRegistry.Types[300] == null)
        {
            Server.Spells.Initializer.Configure();
        }
    }

    public void Dispose() => _world.Dispose();

    [Fact]
    public void AllSixteenDruidSpellsRegisterAt300To315AndCheckSkillAndMana()
    {
        var caster = CreatePlayer();
        caster.Skills[SkillName.AnimalLore].Base = 100.0;
        caster.Skills[SkillName.AnimalTaming].Base = 100.0;
        caster.RawInt = 200;
        caster.Mana = 200;

        for (var i = 0; i < DruidSpellCatalog.Entries.Length; ++i)
        {
            var entry = DruidSpellCatalog.Entries[i];
            var id = 300 + i;

            Assert.Equal(id, entry.SpellId);
            Assert.Equal(SpellbookType.Druid, Spellbook.GetTypeForSpell(id));
            Assert.Equal(entry.SpellType, SpellRegistry.Types[id]);

            var spell = Assert.IsAssignableFrom<DruidSpell>(SpellRegistry.NewSpell(id, caster, null));
            Assert.Equal(entry.RequiredSkill, spell.RequiredSkill);
            Assert.Equal(entry.RequiredMana, spell.RequiredMana);
            Assert.Equal(SkillName.AnimalLore, spell.CastSkill);
            Assert.Equal(SkillName.AnimalTaming, spell.DamageSkill);
        }

        // Low Animal Lore fails CheckCast on high-tier Volcanic Eruption
        caster.Skills[SkillName.AnimalLore].Base = 10.0;
        var volcanic = new VolcanicEruptionSpell(caster);
        Assert.False(volcanic.CheckCast());
    }

    [Fact]
    public void DruidScrollPackAndSpellbookScribeAllSixteenSpells()
    {
        var player = CreatePlayer();
        var book = _world.TrackItem(new DruidSpellbook());
        var pack = _world.TrackItem(new DruidScrollPack(1));

        player.Backpack.DropItem(book);
        player.Backpack.DropItem(pack);
        Assert.Equal(16, pack.Items.Count);
        Assert.Equal(0, book.SpellCount);

        while (pack.Items.Count > 0)
        {
            var scroll = pack.Items[0];
            Assert.True(book.OnDragDrop(player, scroll));
        }

        Assert.Equal(16, book.SpellCount);
        for (var id = 300; id < 316; ++id)
        {
            Assert.True(book.HasSpell(id));
        }

        Assert.Same(book, Spellbook.FindDruid(player));
    }

    [Fact]
    public void OmniMagisAndDruidSpellbookAreAccessibleInsideHoldingBags()
    {
        var player = CreatePlayer();
        var holdingBag = _world.TrackItem(new HugeBagOfHolding());
        var omni = _world.TrackItem(new OmniMagisSpellbook());

        holdingBag.DropItem(omni);
        player.Backpack.DropItem(holdingBag);

        Assert.Same(omni, Spellbook.Find(player, 307)); // Volcanic Eruption (Druid)
        Assert.Same(omni, Spellbook.Find(player, 31));  // Recall (Magery)
        Assert.Same(omni, Spellbook.Find(player, 112)); // Vampiric Embrace (Necromancy)
        Assert.Same(omni, Spellbook.Find(player, 209)); // Sacred Journey (Chivalry)
        Assert.Same(omni, Spellbook.Find(player, 401)); // Confidence (Bushido)
        Assert.Same(omni, Spellbook.Find(player, 506)); // Shadowjump (Ninjitsu)
    }

    [Fact]
    public void SpellCastersKeysStoreDruidReagents()
    {
        var player = CreatePlayer();
        var keys = _world.TrackItem(new TradeResourceStorage(TradeSupplyKind.Spellcasting));
        var water = _world.TrackItem(new SpringWater(25));
        var wood = _world.TrackItem(new PetrifiedWood(30));
        var angel = _world.TrackItem(new DestroyingAngel(15));

        player.Backpack.DropItem(keys);
        player.Backpack.DropItem(water);
        player.Backpack.DropItem(wood);
        player.Backpack.DropItem(angel);

        Assert.True(keys.TryStore(player, water));
        Assert.True(keys.TryStore(player, wood));
        Assert.True(keys.TryStore(player, angel));
        Assert.Equal(25, keys.GetStoredAmount(typeof(SpringWater)));
        Assert.Equal(30, keys.GetStoredAmount(typeof(PetrifiedWood)));
        Assert.Equal(15, keys.GetStoredAmount(typeof(DestroyingAngel)));
    }

    [Fact]
    public void NaturesPassageAndMushroomGatewayRespectTravelRestrictions()
    {
        var caster = CreatePlayer();
        caster.Skills[SkillName.AnimalLore].Base = 100.0;
        caster.Skills[SkillName.AnimalTaming].Base = 100.0;
        caster.RawInt = 200;
        caster.Mana = 200;

        // Wind (Trammel) disallows recall/gate destination via SpellHelper coordinate rules
        var restrictedDest = new Point3D(5200, 100, 0);
        Assert.False(SpellHelper.CheckTravel(caster, Map.Trammel, restrictedDest, TravelCheckType.RecallTo, out _));
        Assert.False(SpellHelper.CheckTravel(caster, Map.Trammel, restrictedDest, TravelCheckType.GateTo, out _));

        var startLoc = caster.Location;
        var passage = new NaturesPassageSpell(caster);
        passage.Effect(restrictedDest, Map.Trammel, true);
        Assert.Equal(startLoc, caster.Location);

        var gate = new MushroomGatewaySpell(caster);
        gate.Effect(restrictedDest, Map.Trammel, true);
        Assert.Equal(startLoc, caster.Location);
    }

    private PlayerMobile CreatePlayer()
    {
        var player = _world.NewPlayer();
        player.AddItem(new Backpack());
        player.MoveToWorld(new Point3D(1824, 2823, 0), Map.Trammel);
        return player;
    }
}
