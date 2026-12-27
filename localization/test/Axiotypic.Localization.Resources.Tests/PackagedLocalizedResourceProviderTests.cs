// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Localization.Resources;

public class PackagedLocalizedResourceProviderTests
{
    private static readonly CultureInfo s_enGb = new("en-GB");
    private static readonly CultureInfo s_enUs = new("en-US");
    private static readonly CultureInfo s_frFr = new("fr-FR");

    private static TestResourceProvider CreateProvider()
    {
        var byCulture = new Dictionary<string, IReadOnlyDictionary<string, string>>
        {
            [""] = new Dictionary<string, string>
            {
                ["Greeting"] = "Hello",
                ["Greeted"] = "Hello, {0}!",
                ["Totals"] = "{0} items for {1:F1}",
                ["BadFormat"] = "{name}",
            },
            ["en-US"] = new Dictionary<string, string>
            {
                ["Greeting"] = "Howdy",
            },
            ["fr-FR"] = new Dictionary<string, string>
            {
                ["Greeting"] = "Bonjour",
                ["Greeted"] = "Bonjour, {0} !",
                ["Totals"] = "{0} articles pour {1:F1}",
            },
        };

        return new TestResourceProvider(new StubResourceManager(byCulture));
    }

    // ---------- Defaults ----------

    [Fact]
    public void LookupCulture_DefaultsToCurrentUICulture()
    {
        var provider = CreateProvider();
        Assert.Same(CultureInfo.CurrentUICulture, provider.LookupCulture);
    }

    [Fact]
    public void PresentationCulture_DefaultsToCurrentCulture()
    {
        var provider = CreateProvider();
        Assert.Same(CultureInfo.CurrentCulture, provider.PresentationCulture);
    }

    [Fact]
    public void LookupCulture_SetToNull_FallsBackToCurrentUICulture()
    {
        var provider = CreateProvider();
        provider.SetLookupCulture(s_enUs);
        provider.SetLookupCulture(null);

        Assert.Same(CultureInfo.CurrentUICulture, provider.LookupCulture);
    }

    [Fact]
    public void PresentationCulture_SetToNull_FallsBackToCurrentCulture()
    {
        var provider = CreateProvider();
        provider.SetPresentationCulture(s_enUs);
        provider.SetPresentationCulture(null);

        Assert.Same(CultureInfo.CurrentCulture, provider.PresentationCulture);
    }

    // ---------- GetString ----------

    [Fact]
    public void GetString_UsesExplicitCulture_WhenProvided()
    {
        var provider = CreateProvider();

        Assert.Equal("Howdy", provider.GetString("Greeting", s_enUs));
        Assert.Equal("Bonjour", provider.GetString("Greeting", s_frFr));
    }

    [Fact]
    public void GetString_FallsBackToInvariant_WhenCultureHasNoResource()
    {
        var provider = CreateProvider();

        Assert.Equal("Hello", provider.GetString("Greeting", s_enGb));
    }

    [Fact]
    public void GetString_UsesLookupCulture_WhenNoCulturePassed()
    {
        var provider = CreateProvider();
        provider.SetLookupCulture(s_enUs);

        Assert.Equal("Howdy", provider.GetString("Greeting"));
    }

    [Fact]
    public void GetString_MissingKey_ThrowsResourceNotFound()
    {
        var provider = CreateProvider();
        var ex = Assert.Throws<ResourceNotFoundException>(() => provider.GetString("DoesNotExist"));
        Assert.Contains("DoesNotExist", ex.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("\t")]
    public void GetString_WhitespaceName_Throws(string name)
    {
        var provider = CreateProvider();
        _ = Assert.Throws<ArgumentException>(() => provider.GetString(name));
    }

    [Fact]
    public void GetString_NullName_Throws()
    {
        var provider = CreateProvider();
        _ = Assert.Throws<ArgumentNullException>(() => provider.GetString(null!));
    }

    // ---------- GetFormattedString ----------

    [Fact]
    public void GetFormattedString_SubstitutesSingleArgument()
    {
        var provider = CreateProvider();
        provider.SetLookupCulture(CultureInfo.InvariantCulture);

        Assert.Equal("Hello, World!", provider.GetFormattedString("Greeted", "World"));
    }

    [Fact]
    public void GetFormattedString_CanFormatACultureAsTheFirstArgument()
    {
        var provider = CreateProvider();
        provider.SetLookupCulture(CultureInfo.InvariantCulture);

        Assert.Equal("Hello, fr-FR!", provider.GetFormattedString("Greeted", args: [s_frFr]));
    }

    [Fact]
    public void GetFormattedString_ExplicitCulture_UsedForLookupAndFormat()
    {
        var provider = CreateProvider();

        provider.SetLookupCulture(CultureInfo.InvariantCulture);
        provider.SetPresentationCulture(CultureInfo.InvariantCulture);
        var french = new CultureInfo("fr-FR", useUserOverride: false);
        french.NumberFormat.NumberDecimalSeparator = "~";

        Assert.Equal("2 articles pour 9~5", provider.GetFormattedString("Totals", french, 2, 9.5m));
    }

    [Fact]
    public void GetFormattedString_UsesPresentationCulture_ForFormatting_WhenCultureNull()
    {
        var provider = CreateProvider();
        provider.SetLookupCulture(s_frFr);
        provider.SetPresentationCulture(CultureInfo.InvariantCulture);

        Assert.Equal("2 articles pour 9.5", provider.GetFormattedString("Totals", 2, 9.5m));
    }

    [Fact]
    public void GetFormattedString_RejectsNamedPlaceholdersAndMissingArguments()
    {
        var provider = CreateProvider();
        _ = Assert.Throws<FormatException>(() => provider.GetFormattedString("BadFormat", "Alice"));
        _ = Assert.Throws<FormatException>(() => provider.GetFormattedString("Greeted"));
    }

    [Fact]
    public void GetFormattedString_ChecksKeyBeforeReadingPresentationCulture()
    {
        var provider = new ThrowingCultureProvider();
        _ = Assert.Throws<ArgumentNullException>("name", () => provider.GetFormattedString(null!));
        _ = Assert.Throws<ResourceNotFoundException>(() => provider.GetFormattedString("Missing"));
    }

    [Fact]
    public void GetFormattedString_MissingKey_ThrowsResourceNotFound()
    {
        var provider = CreateProvider();
        _ = Assert.Throws<ResourceNotFoundException>(() => provider.GetFormattedString("DoesNotExist"));
    }

    // ---------- GetStream ----------

    // StreamResourceTests covers lookups with a real embedded stream.
    [Fact]
    public void GetStream_NullName_Throws()
    {
        var provider = CreateProvider();
        _ = Assert.Throws<ArgumentNullException>(() => provider.GetStream(null!));
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    public void GetStream_WhitespaceName_Throws(string name)
    {
        var provider = CreateProvider();
        _ = Assert.Throws<ArgumentException>(() => provider.GetStream(name));
    }

    private sealed class ThrowingCultureProvider : PackagedLocalizedResourceProvider
    {
        protected override System.Resources.ResourceManager ResourceManager { get; } =
            new StubResourceManager(new Dictionary<string, IReadOnlyDictionary<string, string>>());

        public override CultureInfo PresentationCulture => throw new InvalidOperationException();
    }
}
