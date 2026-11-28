using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Server;
using Server.Engines.Spawners;
using Server.Maps;
using Server.Mobiles;

namespace WorldAudit.Tests;

/// <summary>
/// Deterministic verification for a single mobile type. Every check here can fail; a hollow
/// <c>[StubMobile]</c> (or stub-shaped mobile) can never pass. Mirrors the P1-A slice acceptance
/// in <c>dev-docs/uoex-development/WORLD-AUDIT-BACKLOG.md</c>.
/// </summary>
public static class MobileVerify
{
    public const string CategoryTraitName = "Category";
    public const string MobileVerifyCategory = "MobileVerify";
    public const string MobileEnvVar = "WORLD_AUDIT_MOBILE";

    public sealed record Result(string TypeName, List<string> Failures, List<string> Evidence)
    {
        public bool Passed => Failures.Count == 0;
        public string Summary =>
            $"{(Passed ? "PASS" : "FAIL")} {TypeName}\n" +
            string.Join('\n', Failures.Select(f => $"  - {f}")) +
            (Evidence.Count > 0 ? "\n  evidence:\n" + string.Join('\n', Evidence.Select(e => $"    {e}")) : "");
    }

    public static string RequestedTypeName =>
        Environment.GetEnvironmentVariable(MobileEnvVar) is { Length: > 0 } s ? s : "AnimalTrainer";

    public static Result Verify(string typeName)
    {
        var failures = new List<string>();
        var evidence = new List<string>();

        // 1. Type resolution (AssemblyHandler.FindTypeByName honors [TypeAlias], case-insensitive).
        var type = AssemblyHandler.FindTypeByName(typeName);
        if (type == null)
        {
            failures.Add($"BROKEN_REF: AssemblyHandler.FindTypeByName(\"{typeName}\") returned null.");
            return new Result(typeName, failures, evidence);
        }

        evidence.Add($"resolved type: {type.FullName}");

        if (!typeof(Mobile).IsAssignableFrom(type))
        {
            failures.Add($"NOT_MOBILE: {type.FullName} is not assignable to Server.Mobiles.Mobile.");
            return new Result(typeName, failures, evidence);
        }

        // 2. Constructible + parameterless constructible ctor.
        var constructors = type.GetConstructors(BindingFlags.Public | BindingFlags.Instance);
        var constructibleCtors = constructors
            .Where(c => c.GetCustomAttribute<ConstructibleAttribute>() != null)
            .ToList();

        if (constructibleCtors.Count == 0)
        {
            failures.Add("NOT_CONSTRUCTIBLE: no public constructor marked [Constructible].");
        }

        var hasParameterlessConstructible = constructibleCtors.Any(c => c.GetParameters().Length == 0);
        if (!hasParameterlessConstructible)
        {
            failures.Add("NOT_CONSTRUCTIBLE: no parameterless [Constructible] constructor.");
        }

        // 3. Not a hollow stub. [StubMobile] is a fork marker that does not yet exist; detect by name
        //    and by stub *shape*. A stub can never satisfy this gate.
        if (type.CustomAttributes.Any(a =>
                a.AttributeType.Name is "StubMobile" or "StubMobileAttribute"))
        {
            failures.Add("LOW_FIDELITY_STUB: type is tagged [StubMobile].");
        }

        Mobile mob = null;
        try
        {
            mob = (Mobile)Activator.CreateInstance(type);
        }
        catch (Exception e)
        {
            failures.Add($"CONSTRUCT_THREW: {e.GetType().Name}: {e.Message}");
            return new Result(typeName, failures, evidence);
        }

        try
        {
            var bodyId = mob.Body.BodyID;
            evidence.Add($"Body={bodyId} ({mob.Body.Type}) HitsMax={mob.HitsMax} Str={mob.Str} Dex={mob.Dex} Int={mob.Int}");

            if (bodyId is 0x190 or 0x191 && mob is BaseCreature bc && bc.AI == AIType.AI_Animal)
            {
                // Human-bodied animal AI = hollow stub shape unless explicitly human (e.g. real townfolk are AI_Melee/AI_Vendor).
                failures.Add("LOW_FIDELITY_STUB: Body 0x190/0x191 with AI_Animal (hollow stub shape).");
            }

            if (mob.HitsMax <= 0)
            {
                failures.Add($"NO_HITS: HitsMax={mob.HitsMax}.");
            }

            // Explicitly-human vendors/townfolk legitimately use 0x190/0x191; only flag the animal-AI stub shape above.
            // 4. Serialization round-trip (entity-level, in-memory ModernUO writer/reader).
            VerifySerializationRoundTrip(mob, failures, evidence);

            // 5. Behavior smoke + 6. world spawn. Constructible mobiles must not throw on a placed map.
            VerifyBehaviorAndSpawn(type, failures, evidence);
        }
        finally
        {
            try
            {
                if (!mob.Deleted)
                {
                    mob.Delete();
                }
            }
            catch
            {
                // best-effort cleanup in test harness
            }
        }

        return new Result(typeName, failures, evidence);
    }

    private static void VerifySerializationRoundTrip(Mobile mob, List<string> failures, List<string> evidence)
    {
        var name = mob.Name;
        var body = mob.Body.BodyID;
        var hits = mob.Hits;
        var hitsMax = mob.HitsMax;
        var stam = mob.Stam;
        var mana = mob.Mana;
        var str = mob.Str;
        var dex = mob.Dex;
        var intl = mob.Int;
        var skills = CaptureSkills(mob);

        byte[] buffer;
        int written;
        try
        {
            var writer = new BufferWriter(true);
            mob.Serialize(writer);
            written = (int)writer.Position;
            buffer = writer.Buffer[..written];
            writer.Close();
        }
        catch (Exception e)
        {
            failures.Add($"SERIALIZE_THREW: {e.GetType().Name}: {e.Message}");
            return;
        }

        Mobile restored = null;
        try
        {
            var serialCtor = mob.GetType().GetConstructor(new[] { typeof(Serial) });
            if (serialCtor == null)
            {
                failures.Add("NO_SERIAL_CTOR: no (Serial) constructor for round-trip.");
                return;
            }

            restored = (Mobile)serialCtor.Invoke(new object[] { (Serial)1 });
            var reader = new BufferReader(buffer);
            restored.Deserialize(reader);
        }
        catch (Exception e)
        {
            failures.Add($"DESERIALIZE_THREW: {e.GetType().Name}: {e.Message}");
            restored?.Delete();
            return;
        }

        void Check(string field, object before, object after)
        {
            if (!Equals(before, after))
            {
                failures.Add($"ROUNDTRIP_MISMATCH {field}: before={before} after={after}.");
            }
        }

        Check("Name", name, restored.Name);
        Check("Body", body, restored.Body.BodyID);
        Check("Hits", hits, restored.Hits);
        Check("HitsMax", hitsMax, restored.HitsMax);
        Check("Stam", stam, restored.Stam);
        Check("Mana", mana, restored.Mana);
        Check("Str", str, restored.Str);
        Check("Dex", dex, restored.Dex);
        Check("Int", intl, restored.Int);

        var restoredSkills = CaptureSkills(restored);
        if (skills.Count != restoredSkills.Count)
        {
            failures.Add($"ROUNDTRIP_MISMATCH Skills.Count: before={skills.Count} after={restoredSkills.Count}.");
        }
        else
        {
            foreach (var (skill, baseValue) in skills)
            {
                if (!restoredSkills.TryGetValue(skill, out var after) || Math.Abs(after - baseValue) > 0.0001)
                {
                    failures.Add($"ROUNDTRIP_MISMATCH Skill[{skill}]: before={baseValue} after={(restoredSkills.TryGetValue(skill, out var a) ? a : -1)}.");
                }
            }
        }

        evidence.Add($"round-trip bytes={written} skills={skills.Count}");
        restored.Delete();
    }

    private static SortedDictionary<string, double> CaptureSkills(Mobile mob)
    {
        var dict = new SortedDictionary<string, double>(StringComparer.Ordinal);
        var skills = mob.Skills;
        for (var i = 0; i < skills.Length; i++)
        {
            var s = skills[i];
            if (s != null && Math.Abs(s.Base) > 0.0001)
            {
                dict[s.Name] = s.Base;
            }
        }

        return dict;
    }

    private static void VerifyBehaviorAndSpawn(Type type, List<string> failures, List<string> evidence)
    {
        var map = Map.Trammel ?? Map.Maps[0];
        var loc = new Point3D(100, 100, 0);

        // CanSpawnMobile on the real map BEFORE placing this mobile (it would count itself).
        try
        {
            var canSpawn = map.CanSpawnMobile(loc);
            evidence.Add($"CanSpawnMobile({loc.X},{loc.Y},{loc.Z})={canSpawn}");
            if (!canSpawn)
            {
                failures.Add($"PLACEMENT_FAILURE: map.CanSpawnMobile({loc}) is false.");
            }
        }
        catch (Exception e)
        {
            failures.Add($"CANSPAWN_THREW: {e.GetType().Name}: {e.Message}");
        }

        Mobile mob = null;
        try
        {
            mob = (Mobile)Activator.CreateInstance(type);
            mob.MoveToWorld(loc, map);
        }
        catch (Exception e)
        {
            failures.Add($"PLACEMENT_THREW: {e.GetType().Name}: {e.Message}");
            mob?.Delete();
            return;
        }

        // GenerateLoot smoke.
        if (mob is BaseCreature creature)
        {
            try
            {
                creature.GenerateLoot();
            }
            catch (Exception e)
            {
                failures.Add($"GENERATELOOT_THREW: {e.GetType().Name}: {e.Message}");
            }

            // AIObject.Think x5 no NullReferenceException.
            try
            {
                var ai = creature.AIObject;
                if (ai != null)
                {
                    for (var i = 0; i < 5; i++)
                    {
                        ai.Think();
                    }
                }
            }
            catch (Exception e)
            {
                failures.Add($"THINK_THREW: {e.GetType().Name}: {e.Message}");
            }
        }

        // Kill -> corpse smoke (on a disposable instance).
        Mobile killTarget = null;
        try
        {
            killTarget = (Mobile)Activator.CreateInstance(type);
            killTarget.MoveToWorld(new Point3D(110, 110, 0), map);
            var hpBefore = killTarget.Hits;
            killTarget.Kill();
            evidence.Add($"Kill() ok hpBefore={hpBefore} alive={killTarget.Alive} corpse={(killTarget.Corpse != null)}");
        }
        catch (Exception e)
        {
            failures.Add($"KILL_THREW: {e.GetType().Name}: {e.Message}");
        }
        finally
        {
            try
            {
                if (killTarget != null && !killTarget.Deleted)
                {
                    killTarget.Delete();
                }
            }
            catch
            {
                // best-effort
            }
        }

        try
        {
            if (!mob.Deleted)
            {
                mob.Delete();
            }
        }
        catch
        {
            // best-effort
        }
    }
}
