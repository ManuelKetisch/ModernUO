using System;
using ModernUO.Serialization;
using Server.Items;
using Server.Mobiles;

namespace Server.Engines.BritanniaQuests;

[SerializationGenerator(0)]
public sealed partial class QuestRiftBoss : BaseCreature
{
    public static readonly TimeSpan DefaultIdleDespawn = TimeSpan.FromMinutes(15.0);

    private TimerExecutionToken _despawnToken;

    [SerializableField(0)]
    [SerializedCommandProperty(AccessLevel.GameMaster)]
    private Serial _ownerSerial;

    [SerializableField(1)]
    [SerializedCommandProperty(AccessLevel.GameMaster)]
    private string _questId;

    [SerializableField(2)]
    [SerializedCommandProperty(AccessLevel.GameMaster)]
    private string _objectiveId;

    [SerializableField(3)]
    [SerializedCommandProperty(AccessLevel.GameMaster)]
    private DateTime _despawnAtUtc;

    [Constructible]
    public QuestRiftBoss() : this(Serial.Zero, string.Empty, string.Empty, "Rift Sovereign", 1.0, false)
    {
    }

    public QuestRiftBoss(
        Serial ownerSerial,
        string questId,
        string objectiveId,
        string bossName,
        double bonusHitsScalar = 1.0,
        bool paragonSurge = false
    ) : base(AIType.AI_Mage, FightMode.Closest, 10, 1)
    {
        _ownerSerial = ownerSerial;
        _questId = questId ?? string.Empty;
        _objectiveId = objectiveId ?? string.Empty;
        _despawnAtUtc = Core.Now + DefaultIdleDespawn;

        Name = string.IsNullOrWhiteSpace(bossName) ? "Rift Sovereign" : bossName;
        Title = "the Rift Boss";
        Body = 0x28; // Balron / Greater Daemon silhouette
        BaseSoundID = 357;
        Hue = paragonSurge ? 0x501 : 0x489;

        var scalar = Math.Clamp(bonusHitsScalar, 0.5, 5.0);
        if (paragonSurge)
        {
            scalar *= 1.35;
        }

        SetStr(650, 800);
        SetDex(140, 180);
        SetInt(450, 600);
        SetHits((int)Math.Round(1800 * scalar));
        SetDamage(20, 30);

        SetDamageType(ResistanceType.Physical, 40);
        SetDamageType(ResistanceType.Fire, 30);
        SetDamageType(ResistanceType.Energy, 30);

        SetResistance(ResistanceType.Physical, 55, 65);
        SetResistance(ResistanceType.Fire, 60, 70);
        SetResistance(ResistanceType.Cold, 45, 55);
        SetResistance(ResistanceType.Poison, 60, 70);
        SetResistance(ResistanceType.Energy, 55, 65);

        SetSkill(SkillName.EvalInt, 100.0, 115.0);
        SetSkill(SkillName.Magery, 100.0, 115.0);
        SetSkill(SkillName.MagicResist, 100.0, 115.0);
        SetSkill(SkillName.Tactics, 100.0, 110.0);
        SetSkill(SkillName.Wrestling, 100.0, 110.0);

        Fame = 18000;
        Karma = -18000;
        VirtualArmor = 60;

        if (paragonSurge)
        {
            IsParagon = true;
        }

        ScheduleDespawnTimer();
    }

    public override bool AlwaysMurderer => true;
    public override bool BardImmune => true;
    public override Poison PoisonImmune => Poison.Deadly;

    public override void GenerateLoot()
    {
        AddLoot(LootPack.FilthyRich, 2);
        AddLoot(LootPack.Rich, 1);
    }

    private void ScheduleDespawnTimer()
    {
        _despawnToken.Cancel();
        var remaining = _despawnAtUtc - Core.Now;
        if (remaining <= TimeSpan.Zero)
        {
            remaining = TimeSpan.FromSeconds(1.0);
        }

        Timer.StartTimer(remaining, () =>
        {
            if (!Deleted && Alive && Combatant == null)
            {
                Delete();
            }
            else if (!Deleted && Alive)
            {
                _despawnAtUtc = Core.Now + TimeSpan.FromMinutes(5.0);
                ScheduleDespawnTimer();
            }
        }, out _despawnToken);
    }

    public override void OnDelete()
    {
        _despawnToken.Cancel();
        base.OnDelete();
    }

    public override void OnAfterDelete()
    {
        _despawnToken.Cancel();
        _ownerSerial = Serial.Zero;
        _questId = null;
        _objectiveId = null;
        base.OnAfterDelete();
    }

    [AfterDeserialization]
    private void AfterDeserialization()
    {
        ScheduleDespawnTimer();
    }
}
