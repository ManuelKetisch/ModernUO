using System;
using ModernUO.Serialization;
using Server.Collections;
using Server.ContextMenus;
using Server.Items;
using Server.Mobiles;

namespace Server.Engines.BritanniaQuests;

/// <summary>
/// Dungeon rescue captive mobile.
/// ControlSlots = 0 (no follower cap cost), Commandable = false, Blessed = false (heals allowed, combat vulnerable),
/// and refuses non-stair master teleports via CanTeleportWithMaster.
/// </summary>
[SerializationGenerator(0)]
public sealed partial class QuestCaptiveMobile : BaseCreature
{
    private TimerExecutionToken _watchdogToken;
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
    private bool _rescueInitiated;

    [SerializableField(4)]
    [SerializedCommandProperty(AccessLevel.GameMaster)]
    private bool _rescueCompleted;

    [Constructible]
    public QuestCaptiveMobile() : this(Serial.Zero, string.Empty, string.Empty, "Lost Explorer", "the captive", 600, 0)
    {
    }

    public QuestCaptiveMobile(
        Serial ownerSerial,
        string questId,
        string objectiveId,
        string name,
        string title,
        int hits,
        int outfitPreset
    ) : base(AIType.AI_Melee, FightMode.None, 10, 1)
    {
        _ownerSerial = ownerSerial;
        _questId = questId ?? string.Empty;
        _objectiveId = objectiveId ?? string.Empty;

        Name = string.IsNullOrWhiteSpace(name) ? "Lost Explorer" : name;
        Title = string.IsNullOrWhiteSpace(title) ? "the captive" : title;
        Female = Utility.RandomBool();
        Body = Female ? 0x191 : 0x190;
        Hue = Race.Human.RandomSkinHue();

        // Zero follower slots, non-commandable, healable & damageable (Blessed = false).
        ControlSlots = 0;
        Blessed = false;
        CantWalk = true;

        var clampedHits = Math.Clamp(hits, 200, 2000);
        SetStr(120, 140);
        SetDex(110, 130);
        SetInt(80, 100);
        SetHits(clampedHits);
        SetDamage(4, 8);

        SetResistance(ResistanceType.Physical, 55, 65);
        SetResistance(ResistanceType.Fire, 50, 60);
        SetResistance(ResistanceType.Cold, 50, 60);
        SetResistance(ResistanceType.Poison, 55, 65);
        SetResistance(ResistanceType.Energy, 50, 60);

        ApplyCaptiveOutfit(outfitPreset);
    }

    public PlayerMobile Owner => _ownerSerial != Serial.Zero ? World.FindMobile(_ownerSerial) as PlayerMobile : null;

    public override bool Commandable => false;
    public override bool DeleteCorpseOnDeath => true;
    public override bool IsBondable => false;
    public override bool CanBeRenamedBy(Mobile from) => false;
    public override bool ShowFameTitle => false;

    /// <summary>
    /// Layer 5 anti-portal rule: captive ONLY teleports with master during an active intra-dungeon stair Teleporter scope.
    /// </summary>
    public bool CanTeleportWithMaster(Map targetMap, Point3D targetLoc) =>
        BritanniaQuestEscortService.IsInAllowedDungeonStairScope(Owner, targetMap, targetLoc);

    public void BeginEscortFollow(PlayerMobile pm)
    {
        if (Deleted || pm == null || pm.Deleted)
        {
            return;
        }

        _rescueInitiated = true;
        CantWalk = false;

        // Bind to player with ControlSlots = 0 so it never impacts tamer follower caps.
        ControlSlots = 0;
        SetControlMaster(pm);
        ControlTarget = pm;
        ControlOrder = OrderType.Follow;

        StartWatchdog();
    }

    public void StartWatchdog()
    {
        StopWatchdog();
        if (Deleted || _rescueCompleted)
        {
            return;
        }

        Timer.StartTimer(TimeSpan.FromSeconds(2.0), TimeSpan.FromSeconds(2.0), OnWatchdogTick, out _watchdogToken);
    }

    public void StopWatchdog()
    {
        _watchdogToken.Cancel();
    }

    public void CompleteAndScheduleDespawn()
    {
        _rescueCompleted = true;
        StopWatchdog();
        SetControlMaster(null);
        CantWalk = true;

        _despawnToken.Cancel();
        Timer.StartTimer(TimeSpan.FromSeconds(5.0), () =>
        {
            if (!Deleted)
            {
                Delete();
            }
        }, out _despawnToken);
    }

    private void OnWatchdogTick()
    {
        if (Deleted || !Alive || _rescueCompleted)
        {
            StopWatchdog();
            return;
        }

        BritanniaQuestEscortService.EvaluateEscortTick(this);
    }

    public override void AddNameProperties(IPropertyList list)
    {
        base.AddNameProperties(list);
        if (_rescueCompleted)
        {
            list.Add(1070722, "Rescued Captive");
        }
        else if (_rescueInitiated)
        {
            list.Add(1070722, "Dungeon Escort Captive [No Portals]");
        }
        else
        {
            list.Add(1070722, "Double-click to begin dungeon rescue");
        }
    }

    public override void GetContextMenuEntries(Mobile from, ref PooledRefList<ContextMenuEntry> list)
    {
        base.GetContextMenuEntries(from, ref list);

        if (!_rescueInitiated && !_rescueCompleted && from is PlayerMobile pm && pm.Serial == _ownerSerial)
        {
            list.Add(new AcceptEscortEntry(this));
        }
    }

    public override void OnDoubleClick(Mobile from)
    {
        if (from is not PlayerMobile pm)
        {
            return;
        }

        if (!pm.InRange(Location, 4))
        {
            pm.SendLocalizedMessage(500446); // That is too far away.
            return;
        }

        if (_rescueCompleted)
        {
            Say("Thank you again for leading me to safety!");
            return;
        }

        BritanniaQuestEscortService.TryInitiateRescue(pm, this);
    }

    public override void OnDeath(Container c)
    {
        StopWatchdog();
        _despawnToken.Cancel();

        if (!_rescueCompleted)
        {
            BritanniaQuestEscortService.OnCaptiveDied(this);
        }

        base.OnDeath(c);
    }

    public override void OnDelete()
    {
        StopWatchdog();
        _despawnToken.Cancel();
        base.OnDelete();
    }

    public override void OnAfterDelete()
    {
        StopWatchdog();
        _despawnToken.Cancel();
        _ownerSerial = Serial.Zero;
        _questId = null;
        _objectiveId = null;
        base.OnAfterDelete();
    }

    [AfterDeserialization]
    private void AfterDeserialization()
    {
        ControlSlots = 0;
        if (_rescueCompleted)
        {
            Timer.StartTimer(TimeSpan.FromSeconds(1.0), () =>
            {
                if (!Deleted)
                {
                    Delete();
                }
            }, out _despawnToken);
        }
        else if (_rescueInitiated)
        {
            StartWatchdog();
        }
    }

    private void ApplyCaptiveOutfit(int preset)
    {
        Utility.AssignRandomHair(this);
        if (!Female)
        {
            Utility.AssignRandomFacialHair(this, HairHue);
        }

        var shirtHue = (preset % 4) switch
        {
            1 => 0x59,
            2 => 0x35,
            3 => 0x481,
            _ => 0x44E
        };

        AddWearable(new FancyShirt(shirtHue));
        AddWearable(new LongPants(0x455));
        AddWearable(new Boots(0x44E));
    }

    private void AddWearable(Item item)
    {
        item.Movable = false;
        item.LootType = LootType.Newbied;
        AddItem(item);
    }

    private sealed class AcceptEscortEntry : ContextMenuEntry
    {
        private readonly QuestCaptiveMobile _captive;

        public AcceptEscortEntry(QuestCaptiveMobile captive) : base(6101, 4) // Accept Escort (3006101)
        {
            _captive = captive;
            Color = 0x0481;
        }

        public override void OnClick(Mobile from, IEntity target)
        {
            if (from is PlayerMobile pm && _captive is { Deleted: false })
            {
                BritanniaQuestEscortService.TryInitiateRescue(pm, _captive);
            }
        }
    }
}
