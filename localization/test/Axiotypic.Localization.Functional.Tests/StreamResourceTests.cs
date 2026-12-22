// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Resources;
using Axiotypic.Localization.Resources;

namespace Axiotypic.Localization.Functional.Tests;

public sealed class StreamResourceTests
{
    private const string BaseName = "Axiotypic.Localization.Functional.Tests.Resources.Streams";

    [Fact]
    public void GetStreamReadsAnEmbeddedFile()
    {
        using var stream = new Provider(BaseName).GetStream("Attachment", CultureInfo.GetCultureInfo("fr-FR"));
        using var reader = new StreamReader(stream);

        Assert.Equal("Attached text", reader.ReadLine());
    }

    [Fact]
    public void GetStreamNamesAMissingKey()
    {
        var exception = Assert.Throws<ResourceNotFoundException>(() => new Provider(BaseName).GetStream("Absent"));

        Assert.Contains("Absent", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AResourceOfTheOtherKindThrows()
    {
        var strings = new Provider("Axiotypic.Localization.Functional.Tests.Resources.Strings");

        _ = Assert.Throws<InvalidOperationException>(() => new Provider(BaseName).GetString("Attachment"));
        _ = Assert.Throws<InvalidOperationException>(() => strings.GetStream("Test"));
    }

    [Fact]
    public void ABaseNameWithoutAnEmbeddedFileThrows()
    {
        var provider = new Provider(BaseName + "Absent");

        _ = Assert.Throws<MissingManifestResourceException>(() => provider.GetStream("Attachment"));
        _ = Assert.Throws<MissingManifestResourceException>(() => provider.GetString("Attachment"));
    }

    private sealed class Provider(string baseName) : PackagedLocalizedResourceProvider
    {
        protected override ResourceManager ResourceManager { get; } = new(baseName, typeof(Provider).Assembly);
    }
}
