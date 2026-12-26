// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Localization.Functional.Tests;

public sealed class TranslatedResourceFormattingTests
{
    private static readonly CultureInfo s_french = CultureInfo.GetCultureInfo("fr-FR");

    [Theory]
    [InlineData("fr-FR", "Ada, bonjour!")]
    [InlineData("de-DE", "Hi Ada!")]
    [InlineData("en-US", "Dear Ada, a much longer translated phrase.")]
    public void TranslationCanMoveHolesAndChangeLiteralLengths(string culture, string expected)
    {
        Assert.Equal(expected, ResourceProvider.Default.TranslatedMovement("Ada".AsSpan(), CultureInfo.GetCultureInfo(culture)));
    }

    [Fact]
    public void TranslationCanReorderAndRepeatHolesWithoutReparsingArguments()
    {
        Assert.Equal("B puis {Second} et {Second}.",
            ResourceProvider.Default.TranslatedPair("{Second}".AsSpan(), "B".AsSpan(), s_french));
    }

    [Fact]
    public void TranslationCanAddSuffixAfterNeutralTemplateEndsWithHole()
    {
        Assert.Equal("Ada avec un suffixe.", ResourceProvider.Default.TranslatedSuffix("Ada", s_french));
    }

    [Fact]
    public void EscapedBracesAreLiteralInNeutralAndTranslatedTemplates()
    {
        Assert.Equal("{literal} {Ada} {end}", ResourceProvider.Default.EscapedContent("Ada", CultureInfo.InvariantCulture));
        Assert.Equal("{début} Ada {fin}", ResourceProvider.Default.EscapedContent("Ada", s_french));
    }

    [Fact]
    public void ExplicitCultureControlsLookupAndTypedFormatting()
    {
        Assert.Equal("Le 31/12/2026 : 1234,5",
            ResourceProvider.Default.TypedFormatting(1234.5m, new DateOnly(2026, 12, 31), s_french));
        Assert.Equal("1,5", ResourceProvider.Default.TypeAnnotationOptional(1.5m, s_french));
    }

    [Fact]
    public void SpacesAroundAPlaceholderTypeAreIgnored()
    {
        Assert.Equal("3 / 5", ResourceProvider.Default.SpacedType(3, 5, CultureInfo.InvariantCulture));
        Assert.Equal("3 sur 5", ResourceProvider.Default.SpacedType(3, 5, s_french));
    }

    [Fact]
    public void AnEqualsSignInAValueIsKeptInNeutralAndTranslatedTemplates()
    {
        Assert.Equal("a=b", ResourceProvider.Default.EqualsSign(CultureInfo.InvariantCulture));
        Assert.Equal("=a==b", ResourceProvider.Default.EqualsSign(s_french));
        Assert.Equal("?page=2&size=10", ResourceProvider.Default.EqualsSignAndHoles(2, 10, CultureInfo.InvariantCulture));
        Assert.Equal("?taille=10&page=2", ResourceProvider.Default.EqualsSignAndHoles(2, 10, s_french));
    }

    [Fact]
    public void DefaultLookupAndPresentationCulturesRemainIndependent()
    {
        var provider = new ConfiguredResourceProvider(CultureInfo.InvariantCulture, s_french);
        Assert.Equal("1234,5 / 31/12/2026", provider.TypedFormatting(1234.5m, new DateOnly(2026, 12, 31)));
    }

    [Theory]
    [InlineData("UnknownHole")]
    [InlineData("MissingHole")]
    [InlineData("MismatchedType")]
    [InlineData("UnexpectedType")]
    [InlineData("UnclosedHole")]
    [InlineData("EmptyHole")]
    [InlineData("EmptyType")]
    [InlineData("EmptyName")]
    [InlineData("NestedHole")]
    public void InvalidTranslationNamesResourceWithoutArgumentValues(string key)
    {
        var provider = ResourceProvider.Default;
        const string sensitive = "private-argument";
        var exception = Assert.Throws<FormatException>(() => key switch
        {
            "UnknownHole" => provider.UnknownHole(sensitive, s_french),
            "MissingHole" => provider.MissingHole(sensitive, "other-private", s_french),
            "MismatchedType" => provider.MismatchedType(76543.21m, s_french),
            "UnexpectedType" => provider.UnexpectedType(sensitive, s_french),
            "UnclosedHole" => provider.UnclosedHole(sensitive, s_french),
            "EmptyHole" => provider.EmptyHole(sensitive, s_french),
            "EmptyType" => provider.EmptyType(76543.21m, s_french),
            "EmptyName" => provider.EmptyName(76543.21m, s_french),
            "NestedHole" => provider.NestedHole(sensitive, s_french),
            _ => throw new InvalidOperationException(),
        });
        Assert.Contains(key, exception.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(sensitive, exception.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("76543", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ParameterNamesCannotCollideWithGeneratedLocalsOrCultureParameter()
    {
        Assert.Equal("a / b / c / d / e", ResourceProvider.Default.ReservedNames("a", "b", "c", "d", "e"));
    }

    [Fact]
    public void FormatterNameCannotCollideWithResourceKeyOrDeclaredProviderMember()
    {
        Assert.Equal("resource-name", ResourceProvider.Default.__AxiotypicResourceFormatEnumerator());
        Assert.Equal("declared-member", ResourceProvider.DeclaredMember());
        Assert.Equal("Ada, bonjour!", ResourceProvider.Default.TranslatedMovement("Ada", s_french));
    }

    [Fact]
    public void RawTokenAliasesCanShareOneNormalizedParameter()
    {
        Assert.Equal("A / A", ResourceProvider.Default.AliasNames("A", CultureInfo.InvariantCulture));
        Assert.Equal("A et A", ResourceProvider.Default.AliasNames("A", s_french));
    }

    [Fact]
    public void MixedAliasesKeepTheOrderOfTheFirstOccurrence()
    {
        Assert.Equal("Ada 7 Ada 7", ResourceProvider.Default.MixedAliases("Ada", 7, CultureInfo.InvariantCulture));
        Assert.Equal("7 pour Ada et Ada", ResourceProvider.Default.MixedAliases("Ada", 7, s_french));
    }

    [Fact]
    public void EscapesInNeutralPlaceholdersMatchTheEmbeddedMessage()
    {
        Assert.Equal("Ada\n7 \\u007b", ResourceProvider.Default.EscapedTokens("Ada", 7, CultureInfo.InvariantCulture));
        Assert.Equal("7 pour Ada", ResourceProvider.Default.EscapedTokens("Ada", 7, s_french));
    }

    [Fact]
    public void ParameterlessEscapedBracesAreUnescapedInNeutralAndSatelliteTemplates()
    {
        Assert.Equal("{alpha} and {beta}", ResourceProvider.Default.ParameterlessEscaped(CultureInfo.InvariantCulture));
        Assert.Equal("{un} et {deux}", ResourceProvider.Default.ParameterlessEscaped(s_french));
        Assert.Equal("plain", ResourceProvider.Default.SatelliteOnlyEscaped(CultureInfo.InvariantCulture));
        Assert.Equal("{satellite}", ResourceProvider.Default.SatelliteOnlyEscaped(s_french));
    }

    [Fact]
    public void VerbatimPrefixedAndNullableBclHoleTypesFormatCorrectly()
    {
        var guid = Guid.Parse("00000000-0000-0000-0000-000000000042");
        Assert.Equal(
            "x / x / y / 12/31/2026 / 00000000-0000-0000-0000-000000000042",
            ResourceProvider.Default.VerbatimAndNullableHoles("x", "y", new DateOnly(2026, 12, 31), guid, CultureInfo.InvariantCulture));
        Assert.Equal(
            "x / x / y /  / ",
            ResourceProvider.Default.VerbatimAndNullableHoles("x", "y", null, null, CultureInfo.InvariantCulture));
    }

    private sealed class ConfiguredResourceProvider : ResourceProvider
    {
        public ConfiguredResourceProvider(CultureInfo lookup, CultureInfo presentation)
        {
            LookupCulture = lookup;
            PresentationCulture = presentation;
        }
    }
}
