using System;
using System.Reflection;
using System.Threading;
using Server;
using Server.Items;
using Server.Misc;
using Server.Movement;
using Server.PathAlgorithms;
using Server.Tests.Maps;
using Server.Tests.Terrain;

namespace WorldAudit.Tests;

/// <summary>
/// Process-wide headless ModernUO bootstrap for the WorldAudit test host. Mirrors UOContent.Tests'
/// <c>TestServerInitializer</c> (and Server.Tests'): generated synthetic tile data, no client files,
/// real Server.dll + UOContent.dll, real <see cref="World.Load"/> once. Never touches live saves;
/// callers needing a disposable save copy operate on a temp directory (see P1-E).
/// </summary>
internal static class WorldAuditTestServerInitializer
{
    private static bool _initialized;
    private static readonly Lock _lock = new();

    public static void Initialize()
    {
        lock (_lock)
        {
            if (_initialized)
            {
                return;
            }

            Core.ApplicationAssembly = Assembly.GetExecutingAssembly();
            Core.LoopContext = new EventLoopContext();
            Core.Expansion = Expansion.EJ;

            ServerConfiguration.Load(true);
            ServerConfiguration.AssemblyDirectories.Add(Core.BaseDirectory);

            // TileData's static cctor short-circuits under xUnit; load generated tiledata.mul first.
            SyntheticWorld.LoadData();

            AssemblyHandler.LoadAssemblies(["Server.dll", "UOContent.dll"]);

            SkillsInfo.Configure();

            // Seed the loop clock as Main.cs does before the Configure sweep. Core._now is
            // internal to Server (InternalsVisibleTo does not name this assembly); set by reflection
            // rather than editing the engine.
            typeof(Core).GetField("_now", BindingFlags.NonPublic | BindingFlags.Static)
                ?.SetValue(null, DateTime.UtcNow);

            // Timer wheel must exist before NetState.Configure().
            Server.Timer.Init(0);
            Server.Network.NetState.Configure();
            TestMapDefinitions.ConfigureTestMapDefinitions();
            SyntheticWorld.StampTerrain();

            BitmapAStarAlgorithm.Configure();

            World.Configure();
            Server.Accounting.Accounts.Configure();
            RaceDefinitions.Configure();
            Server.Movement.Movement.Configure();
            MovementImpl.Configure();
            PathFollower.Configure();
            World.Load();
            World.ExitSerializationThreads();
            DecayScheduler.Configure();
            // Without npc-speeds.json every BaseCreature constructor throws.
            Server.Mobiles.NPCSpeeds.Configure();
            Server.Engines.Spawners.SpawnerJsonSerializer.Configure();

            _initialized = true;
        }
    }
}
