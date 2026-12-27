// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Localization.Resources;

public class ResourceNotFoundExceptionTests
{
    [Fact]
    public void ThrownByProvider_IncludesKeyInMessage()
    {
        var provider = new TestResourceProvider(new StubResourceManager(
            new Dictionary<string, IReadOnlyDictionary<string, string>>()));

        var ex = Assert.Throws<ResourceNotFoundException>(() => provider.GetString("MissingResource.Key"));

        Assert.Contains("MissingResource.Key", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void IsSealed()
    {
        Assert.True(typeof(ResourceNotFoundException).IsSealed);
    }

    [Fact]
    public void MissingKeyCannotInsertLineBreaksOrTerminalControls()
    {
        var provider = new TestResourceProvider(new StubResourceManager(
            new Dictionary<string, IReadOnlyDictionary<string, string>>()));

        var ex = Assert.Throws<ResourceNotFoundException>(() => provider.GetString("Café\r\n\u001b\u2028\u2029"));

        Assert.Contains(@"Café\u000D\u000A\u001B\u2028\u2029", ex.Message, StringComparison.Ordinal);
    }
}
