using Xunit;

namespace WorldAudit.Tests;

[CollectionDefinition("WorldAudit Sequential", DisableParallelization = true)]
public class WorldAuditFixture : ICollectionFixture<WorldAuditFixture>
{
    public WorldAuditFixture() => WorldAuditTestServerInitializer.Initialize();
}
