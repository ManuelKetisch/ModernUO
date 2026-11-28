using Xunit;

namespace WorldAudit.Tests;

[Collection("WorldAudit Sequential")]
public class MobileVerifyTests
{
    [Fact]
    [Trait(MobileVerify.CategoryTraitName, MobileVerify.MobileVerifyCategory)]
    public void Mobile_FullyVerified()
    {
        var result = MobileVerify.Verify(MobileVerify.RequestedTypeName);
        Assert.True(result.Passed, result.Summary);
    }
}
