// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections;
using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using System.Resources;
using System.Xml.Linq;
using Axiotypic.Localization.Generators.Resources;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Text;

namespace Axiotypic.Localization.Generators.Tests.Resources;

public sealed class ResourceProviderOptionsTests
{
    private const string AttributeProperty = "build_property.ResourceProviderAttribute";
    private const string BaseProperty = "build_property.ResourceProviderBase";
    private const string PrefixProperty = "build_property.ResourceProviderDiagnosticPrefix";

    private const string DefaultBase = "global::Axiotypic.Localization.Resources.PackagedLocalizedResourceProvider";

    private const string Provider = """
        namespace App;
        public sealed class Strings;
        [Axiotypic.Localization.Resources.ResourceProvider(typeof(Strings))]
        public partial class Messages;
        """;

    // Both the default types and a host's own, so either can be selected by the options.
    private const string Types = """
        using System;
        using System.Globalization;
        using System.Resources;

        namespace Axiotypic.Localization.Resources
        {
            [AttributeUsage(AttributeTargets.Class)]
            public sealed class ResourceProviderAttribute(Type resource) : Attribute
            {
                public Type Resource { get; } = resource;
            }

            public abstract class PackagedLocalizedResourceProvider
            {
                protected CultureInfo? LookupCulture { get; set; }
                protected CultureInfo PresentationCulture { get; set; } = CultureInfo.InvariantCulture;
                protected abstract ResourceManager ResourceManager { get; }
                protected string GetString(string name, CultureInfo? culture = null) => name;
            }
        }

        namespace Acme.Text
        {
            [AttributeUsage(AttributeTargets.Class, AllowMultiple = true)]
            public sealed class TextsAttribute(Type resource) : Attribute
            {
                public Type Resource { get; } = resource;
            }

            public abstract class TextProvider
            {
                protected CultureInfo? LookupCulture { get; set; }
                protected CultureInfo PresentationCulture { get; set; } = CultureInfo.InvariantCulture;
                protected abstract ResourceManager ResourceManager { get; }
                protected string GetString(string name, CultureInfo? culture = null) => name;
            }

            public static class Nested
            {
                [AttributeUsage(AttributeTargets.Class)]
                public sealed class TextsAttribute(Type resource) : Attribute
                {
                    public Type Resource { get; } = resource;
                }

                public abstract class TextProvider : Acme.Text.TextProvider;
            }
        }
        """;

    private const string Restext = """
        Plain = Hello!
        Greeting = Hello, {name}
        """;

    private static readonly ImmutableArray<MetadataReference> s_references =
    [
        .. ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!)
            .Split(Path.PathSeparator)
            .Select(static path => MetadataReference.CreateFromFile(path)),
    ];

    public static TheoryData<string?, string?, string> MarkedProviders => new()
    {
        // No properties, and the empty values CompilerVisibleProperty passes for unset properties, keep the default types.
        { null, null, $"partial class DefaultMarked : {DefaultBase}" },
        { "", " ", $"partial class DefaultMarked : {DefaultBase}" },
        { "Acme.Text.TextsAttribute", "Acme.Text.TextProvider", "partial class AcmeMarked : global::Acme.Text.TextProvider" },
        {
            "global::Acme.Text.Nested+TextsAttribute",
            "global::Acme.Text.Nested+TextProvider",
            "partial class NestedMarked : global::Acme.Text.Nested.TextProvider"
        },
    };

    [Theory]
    [MemberData(nameof(MarkedProviders))]
    public void ConfiguredAttributeSelectsProvidersAndConfiguredBaseIsInherited(
        string? attribute,
        string? baseType,
        string expectedDeclaration)
    {
        const string providers = """
            namespace App
            {
                public sealed class Strings;

                [Axiotypic.Localization.Resources.ResourceProvider(typeof(Strings))]
                public partial class DefaultMarked;

                [Acme.Text.Texts(typeof(Strings))]
                public partial class AcmeMarked;

                [Acme.Text.Nested.Texts(typeof(Strings))]
                public partial class NestedMarked;
            }
            """;

        var properties = new Dictionary<string, string>();
        if (attribute is not null)
        {
            properties[AttributeProperty] = attribute;
        }

        if (baseType is not null)
        {
            properties[BaseProperty] = baseType;
        }

        var run = Run(providers, Restext, properties);

        var generated = Assert.Single(run.Result.GeneratedSources).SourceText.ToString();
        Assert.Contains(expectedDeclaration, generated, StringComparison.Ordinal);
        Assert.Contains("public string Greeting(global::System.ReadOnlySpan<char> name", generated, StringComparison.Ordinal);
        Assert.Empty(run.Result.Diagnostics);
        Assert.Empty(run.Compilation.GetDiagnostics(TestContext.Current.CancellationToken).Where(static d => d.Severity == DiagnosticSeverity.Error));
    }

    [Fact]
    public void CustomNamesGenerateNoDefaultTypeNames()
    {
        const string providers = """
            namespace App
            {
                public sealed class Strings;

                [Acme.Text.Texts(typeof(Strings))]
                public partial class AcmeMarked;
            }
            """;

        var run = Run(providers, Restext, new Dictionary<string, string>
        {
            [AttributeProperty] = "Acme.Text.TextsAttribute",
            [BaseProperty] = "Acme.Text.TextProvider",
        });

        var generated = Assert.Single(run.Result.GeneratedSources).SourceText.ToString();
        Assert.DoesNotContain("Axiotypic.Localization", generated, StringComparison.Ordinal);
        Assert.Empty(run.Compilation.GetDiagnostics(TestContext.Current.CancellationToken).Where(static d => d.Severity == DiagnosticSeverity.Error));
    }

    [Fact]
    public void CustomPrefixStartsEveryDiagnosticId()
    {
        const string providers = """
            namespace App
            {
                public sealed class Strings;

                public sealed class Missing;

                [Axiotypic.Localization.Resources.ResourceProvider(typeof(Strings))]
                public partial class WithErrors;

                [Axiotypic.Localization.Resources.ResourceProvider(typeof(Missing))]
                public partial class WithoutFile;
            }
            """;

        var run = Run(providers, "Empty = {}\nInvalid-Key = value", new Dictionary<string, string>
        {
            [PrefixProperty] = "ACME_LOC",
        });

        Assert.Equal<string>(
            ["ACME_LOC0003", "ACME_LOC0007", "ACME_LOC0008"],
            run.Result.Diagnostics.Select(static d => d.Id).Order(StringComparer.Ordinal));
    }

    [Theory]
    [InlineData("ACME LOC")]
    [InlineData("1LOC")]
    [InlineData("_LOC")]
    [InlineData("LOC-")]
    [InlineData("LÖC")]
    public void InvalidPrefixIsReportedAndDefaultUsed(string prefix)
    {
        const string providers = """
            namespace App
            {
                public sealed class Strings;

                [Axiotypic.Localization.Resources.ResourceProvider(typeof(Strings))]
                public partial class WithErrors;
            }
            """;

        var run = Run(providers, "Empty = {}", new Dictionary<string, string> { [PrefixProperty] = prefix });

        var rejected = Assert.Single(run.Result.Diagnostics, static d => d.Id == "AXRG0013");
        Assert.Equal(DiagnosticSeverity.Warning, rejected.Severity);
        Assert.Contains($"'{prefix}'", rejected.GetMessage(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal);
        Assert.Contains(run.Result.Diagnostics, static d => d.Id == Diagnostics.Default.EmptyHoleDiagnosticId);
    }

    [Theory]
    [InlineData("AXRG", true)]
    [InlineData("Loc", true)]
    [InlineData("A1_b", true)]
    [InlineData("", false)]
    [InlineData("9A", false)]
    [InlineData("A.B", false)]
    public void PrefixValidityFollowsDiagnosticIdRules(string prefix, bool valid)
    {
        Assert.Equal(valid, Diagnostics.IsValidPrefix(prefix));
    }

    [Fact]
    public void AnUnrelatedAttributeWithAnArrayArgumentDoesNotStopGeneration()
    {
        const string providers = Provider + """

            public sealed class UsesAttribute(params System.Type[] types) : System.Attribute
            {
                public System.Type[] Types { get; } = types;
            }
            [Uses(typeof(string))]
            public class Unrelated;
            """;

        var run = Run(providers, Restext, new Dictionary<string, string>());

        Assert.Null(run.Result.Exception);
        Assert.Empty(run.Result.Diagnostics);
        Assert.Contains("public string Greeting(", Assert.Single(run.Result.GeneratedSources).SourceText.ToString(), StringComparison.Ordinal);
        AssertCompiles(run.Compilation);
    }

    [Fact]
    public void AnExactFileNameTakesPrecedenceOverACaseInsensitiveMatch()
    {
        var driver = CreateDriver("Wrong = no", new Dictionary<string, string>(), "/src/strings.restext")
            .AddAdditionalTexts([new InMemoryText("/src/Strings.restext", "Right = yes")])
            .RunGeneratorsAndUpdateCompilation(CreateCompilation(Provider), out var output, out _, TestContext.Current.CancellationToken);

        var messages = output.GetTypeByMetadataName("App.Messages")!;
        Assert.Empty(driver.GetRunResult().Diagnostics);
        Assert.Empty(messages.GetMembers("Wrong"));
        _ = Assert.Single(messages.GetMembers("Right"));
        AssertCompiles(output);
    }

    [Fact]
    public void EachPartialPartReportsOnlyItsOwnAttribute()
    {
        const string providers = """
            using Provider = Axiotypic.Localization.Resources.ResourceProviderAttribute;

            namespace App
            {
                public sealed class Strings;

                [Provider(typeof(Strings))]
                public partial class Split;

                [System.ComponentModel.TypeConverter(typeof(object))]
                public partial class Split;
            }
            """;

        var run = Run(providers, Restext, new Dictionary<string, string>());

        Assert.Null(run.Result.Exception);
        Assert.Equal("App.Split.g.cs", Assert.Single(run.Result.GeneratedSources).HintName);
        Assert.Empty(run.Compilation.GetDiagnostics(TestContext.Current.CancellationToken).Where(static d => d.Severity == DiagnosticSeverity.Error));
    }

    [Fact]
    public void RepeatedAttributeGeneratesOneProvider()
    {
        const string providers = """
            namespace App
            {
                public sealed class Strings;

                public sealed class Other;

                [Acme.Text.Texts(typeof(Strings))]
                [Acme.Text.Texts(typeof(Other))]
                public partial class Twice;
            }
            """;

        var run = Run(providers, Restext, new Dictionary<string, string>
        {
            [AttributeProperty] = "Acme.Text.TextsAttribute",
            [BaseProperty] = "Acme.Text.TextProvider",
        });

        Assert.Null(run.Result.Exception);
        var generated = Assert.Single(run.Result.GeneratedSources).SourceText.ToString();
        Assert.Contains("typeof(global::App.Strings)", generated, StringComparison.Ordinal);
    }

    [Fact]
    public void ResourceTypeAndNamespaceCanBeKeywords()
    {
        const string providers = """
            namespace Example.@event;
            public sealed class @string;

            [Axiotypic.Localization.Resources.ResourceProvider(typeof(@string))]
            public partial class Messages;
            """;

        var run = Run(providers, Restext, new Dictionary<string, string>(), "/src/string.restext");

        Assert.Empty(run.Result.Diagnostics);
        var source = Assert.Single(run.Result.GeneratedSources).SourceText.ToString();
        Assert.Contains("typeof(global::Example.@event.@string)", source, StringComparison.Ordinal);
        AssertCompiles(run.Compilation);
    }

    [Fact]
    public void ProviderCanBeAKeyword()
    {
        const string providers = """
            namespace App;
            public sealed class Strings;

            [Axiotypic.Localization.Resources.ResourceProvider(typeof(Strings))]
            public partial class @class;

            public static class Caller
            {
                public static string Get() => @class.Default.Plain();
            }
            """;

        var run = Run(providers, Restext, new Dictionary<string, string>());

        Assert.Empty(run.Result.Diagnostics);
        AssertCompiles(run.Compilation);
    }

    [Fact]
    public void CaseDistinctProvidersBothGenerateAccessors()
    {
        const string providers = """
            namespace App;
            public sealed class Strings;

            [Axiotypic.Localization.Resources.ResourceProvider(typeof(Strings))]
            public partial class Messages;
            [Axiotypic.Localization.Resources.ResourceProvider(typeof(Strings))]
            public partial class messages;

            public static class Caller
            {
                public static string Get() => Messages.Default.Plain() + messages.Default.Plain();
            }
            """;

        var run = Run(providers, Restext, new Dictionary<string, string>());

        Assert.Empty(run.Result.Diagnostics);
        Assert.Equal(2, run.Result.GeneratedSources.Length);
        Assert.Distinct(run.Result.GeneratedSources.Select(static s => s.HintName), StringComparer.OrdinalIgnoreCase);
        AssertCompiles(run.Compilation);
    }

    [Theory]
    [InlineData("partial class Messages<T>")]
    [InlineData("partial record Messages")]
    [InlineData("class Messages")]
    [InlineData("static partial class Messages")]
    [InlineData("abstract partial class Messages")]
    [InlineData("file partial class Messages")]
    public void UnsupportedProviderIsDiagnosedOnItsName(string declaration)
    {
        var providers = $$"""
            namespace App;
            public sealed class Strings;

            [Axiotypic.Localization.Resources.ResourceProvider(typeof(Strings))]
            {{declaration}};
            """;

        var run = Run(providers, Restext, new Dictionary<string, string> { [PrefixProperty] = "LOC" });

        var diagnostic = Assert.Single(run.Result.Diagnostics);
        Assert.Equal("LOC0014", diagnostic.Id);
        Assert.Equal(DiagnosticSeverity.Error, diagnostic.Severity);
        Assert.Equal("/src/Providers.cs", diagnostic.Location.GetLineSpan().Path);
        Assert.Equal("Messages", SourceText.From(providers).ToString(diagnostic.Location.SourceSpan));
        Assert.Empty(run.Result.GeneratedSources);
        AssertCompiles(run.Compilation);
    }

    [Theory]
    [InlineData("file partial class Outer")]
    [InlineData("class Outer")]
    public void AProviderInsideATypeThatCannotBeReopenedIsDiagnosed(string outer)
    {
        var providers = $$"""
            namespace App;
            public sealed class Strings;

            {{outer}}
            {
                public partial class Inner
                {
                    [Axiotypic.Localization.Resources.ResourceProvider(typeof(Strings))]
                    public partial class Messages;
                }
            }
            """;

        var run = Run(providers, Restext, new Dictionary<string, string>());

        Assert.Equal("AXRG0014", Assert.Single(run.Result.Diagnostics).Id);
        Assert.Empty(run.Result.GeneratedSources);
    }

    [Theory]
    [InlineData("Default")]
    [InlineData("ResourceManager")]
    [InlineData("s_stringsResourceManager")]
    [InlineData("SetLookupCulture")]
    public void AProviderNameCannotMatchAGeneratedMember(string name)
    {
        var run = Run(Provider.Replace("Messages", name, StringComparison.Ordinal), Restext, new Dictionary<string, string>());

        Assert.Equal("AXRG0014", Assert.Single(run.Result.Diagnostics).Id);
        Assert.Empty(run.Result.GeneratedSources);
        AssertCompiles(run.Compilation);
    }

    [Theory]
    [InlineData("file class Strings", "Strings")]
    [InlineData("class Strings<T>", "Strings<int>")]
    public void AnUnsupportedResourceTypeIsDiagnosed(string declaration, string marker)
    {
        var providers = $$"""
            namespace App;
            {{declaration}};
            [Axiotypic.Localization.Resources.ResourceProvider(typeof({{marker}}))]
            public partial class Messages;
            """;

        var run = Run(providers, Restext, new Dictionary<string, string>());

        Assert.Equal("AXRG0016", Assert.Single(run.Result.Diagnostics).Id);
        Assert.Empty(run.Result.GeneratedSources);
    }

    [Theory]
    [InlineData("App.base")]
    [InlineData("App.@base")]
    [InlineData("App.Custom<int>")]
    public void TheBaseTypeCanContainKeywordsOrTypeArguments(string baseType)
    {
        const string providers = Provider + """

            public abstract class @base : Acme.Text.TextProvider;
            public abstract class Custom<T> : Acme.Text.TextProvider;
            """;
        var run = Run(providers, Restext, new Dictionary<string, string> { [BaseProperty] = baseType });

        Assert.Empty(run.Result.Diagnostics);
        AssertCompiles(run.Compilation);
    }

    [Theory]
    [InlineData("App..Provider")]
    [InlineData("App.Provider, IFoo")]
    [InlineData("App.Provider //")]
    public void AnInvalidBaseTypeIsDiagnosedOnceAndNeverEmitted(string baseType)
    {
        var run = Run(Provider, Restext, new Dictionary<string, string>
        {
            [BaseProperty] = baseType,
            [PrefixProperty] = "LOC",
        });

        Assert.Equal("LOC0017", Assert.Single(run.Result.Diagnostics).Id);
        Assert.Empty(run.Result.GeneratedSources);
    }

    [Theory]
    [InlineData("Messages")]
    [InlineData("GetString")]
    [InlineData("GetStream")]
    [InlineData("GetFormattedString")]
    [InlineData("De\u200Bfault")]
    [InlineData("s_stringsResourceManager")]
    public void AConflictingKeyIsDiagnosedAndOtherKeysStillCompile(string key)
    {
        const string providers = """
            namespace App;
            public sealed class Strings;

            [Axiotypic.Localization.Resources.ResourceProvider(typeof(Strings))]
            public partial class @Messages;
            """;
        var text = $"Plain = Hello!\n{key} = {{name:string}}";
        var run = Run(providers, text, new Dictionary<string, string>());

        var diagnostic = Assert.Single(run.Result.Diagnostics);
        Assert.Equal("AXRG0007", diagnostic.Id);
        Assert.Equal("/src/Strings.restext", diagnostic.Location.GetLineSpan().Path);
        Assert.Equal(key, SourceText.From(text).ToString(diagnostic.Location.SourceSpan));
        var generated = Assert.Single(run.Result.GeneratedSources).SourceText.ToString();
        Assert.DoesNotContain($"public string {key}(", generated, StringComparison.Ordinal);
        Assert.Contains("public string Plain(", generated, StringComparison.Ordinal);
        AssertCompiles(run.Compilation);
    }

    [Fact]
    public void AKeyMatchingOneProviderIsAvailableToAnotherProviderOfTheSameFile()
    {
        const string providers = """
            namespace App;
            public sealed class Strings;
            [Axiotypic.Localization.Resources.ResourceProvider(typeof(Strings))]
            public partial class Messages;
            [Axiotypic.Localization.Resources.ResourceProvider(typeof(Strings))]
            public partial class Labels;
            """;

        var run = Run(providers, "Messages = Hello", new Dictionary<string, string>());

        Assert.Equal("AXRG0007", Assert.Single(run.Result.Diagnostics).Id);
        var labels = Assert.Single(run.Result.GeneratedSources, static s => s.HintName == "App.Labels.g.cs");
        Assert.Contains("public string Messages(", labels.SourceText.ToString(), StringComparison.Ordinal);
        AssertCompiles(run.Compilation);
    }

    [Theory]
    [InlineData("(typeof(Strings)!)")]
    [InlineData("checked(typeof(Strings))")]
    [InlineData("unchecked(typeof(Strings))")]
    [InlineData("checked((unchecked(typeof(Strings)))!)")]
    public void AResourceTypeCanUseAnEquivalentExpression(string expression)
    {
        var provider = Provider.Replace("typeof(Strings)", expression, StringComparison.Ordinal);

        var run = Run(provider, Restext, new Dictionary<string, string>());

        AssertCompiles(run.Compilation);
        Assert.Empty(run.Result.Diagnostics);
        Assert.Single(run.Result.GeneratedSources);
    }

    [Fact]
    public void GeneratedLocalsAvoidParametersWithTrailingUnderscores()
    {
        const string text = "Total = {cultureInfo}{cultureInfo_}{__format}{__format_}{__found0}{__found0_}{CultureInfo}";
        var run = Run(Provider, text, new Dictionary<string, string>());

        Assert.Empty(run.Result.Diagnostics);
        var method = Assert.IsAssignableFrom<IMethodSymbol>(Assert.Single(
            run.Compilation.GetTypeByMetadataName("App.Messages")!.GetMembers("Total")));
        Assert.Equal<string>(
            ["cultureInfo", "cultureInfo_", "__format", "__format_", "__found0", "__found0_", "cultureInfo__"],
            method.Parameters.Select(static p => p.Name));
        AssertCompiles(run.Compilation);
    }

    [Fact]
    public void FormattingCharactersStayInResourcesButNotInGeneratedIdentifiers()
    {
        const string text = "First\u200DName = {culture\u200BInfo}";
        var run = Run(Provider, text, new Dictionary<string, string>());

        Assert.Empty(run.Result.Diagnostics);
        var method = Assert.IsAssignableFrom<IMethodSymbol>(Assert.Single(
            run.Compilation.GetTypeByMetadataName("App.Messages")!.GetMembers("FirstName")));
        Assert.Equal<string>(["cultureInfo", "cultureInfo_"], method.Parameters.Select(static p => p.Name));
        var literals = Assert.Single(run.Result.GeneratedSources).SyntaxTree.GetRoot(TestContext.Current.CancellationToken)
            .DescendantTokens().Where(static token => token.IsKind(SyntaxKind.StringLiteralToken)).Select(static token => token.ValueText);
        Assert.Contains("First\u200DName", literals);
        Assert.Contains("culture\u200BInfo", literals);
        AssertCompiles(run.Compilation);
    }

    [Fact]
    public void TwoKeysCannotGenerateTheSameCSharpName()
    {
        var run = Run(Provider, "First\u200DName = first\nFirstName = second", new Dictionary<string, string>());

        Assert.Equal("AXRG0006", Assert.Single(run.Result.Diagnostics).Id);
        AssertCompiles(run.Compilation);
    }

    [Fact]
    public void DiagnosticPositionsFollowSourceLinesInsideAResourceValue()
    {
        const string text = "Key = first\u2028{}";
        var run = Run(Provider, text, new Dictionary<string, string>());

        var diagnostic = Assert.Single(run.Result.Diagnostics);
        Assert.Equal("AXRG0003", diagnostic.Id);
        Assert.Equal(new LinePositionSpan(new LinePosition(1, 0), new LinePosition(1, 2)), diagnostic.Location.GetLineSpan().Span);
    }

    [Fact]
    public void MethodsMatchTheResourcesThatTheBuildEmbeds()
    {
        const string providers = """
            namespace App;
            public sealed class KeyRules;

            [Axiotypic.Localization.Resources.ResourceProvider(typeof(KeyRules))]
            public partial class Messages;
            """;

        // MSBuild compiled the same file into this assembly.
        var text = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Resources", "KeyRules.restext"));
        var assembly = typeof(ResourceProviderOptionsTests).Assembly;
        using var stream = assembly.GetManifestResourceStream(
            "Axiotypic.Localization.Generators.Tests.Resources.KeyRules.resources");
        Assert.NotNull(stream);
        using var reader = new ResourceReader(stream);
        var embedded = reader.Cast<DictionaryEntry>()
            .ToDictionary(static entry => (string)entry.Key, static entry => (string)entry.Value!);

        var run = Run(providers, text, new Dictionary<string, string>(), "/src/KeyRules.restext");

        var methods = run.Compilation.GetTypeByMetadataName("App.Messages")!.GetMembers()
            .OfType<IMethodSymbol>()
            .Where(static method => method.DeclaredAccessibility == Accessibility.Public
                && method.MethodKind == MethodKind.Ordinary)
            .ToDictionary(static method => method.Name);

        Assert.Equal(
            embedded.Keys.Where(SyntaxFacts.IsValidIdentifier).Order(StringComparer.Ordinal),
            methods.Keys.Order(StringComparer.Ordinal));
        Assert.All(methods, method => Assert.Equal(
            embedded[method.Key].Contains("{name}", StringComparison.Ordinal),
            method.Value.Parameters.Any(static parameter => parameter.Name == "name")));

        // The keys without a method are diagnosed, not dropped.
        Assert.Equal<string>(
            ["TwoSpaces ", "TabBefore\t", "  IndentedBySpaces", "\tIndentedByTab"],
            run.Result.Diagnostics.Select(d => SourceText.From(text).ToString(d.Location.SourceSpan)));
        Assert.All(run.Result.Diagnostics, static d => Assert.Equal("AXRG0007", d.Id));
    }

    [Fact]
    public void KeysThatDifferOnlyByCaseAreDuplicates()
    {
        // The .resources format holds only one of them.
        using var writer = new ResourceWriter(Stream.Null);
        writer.AddResource("Greeting", "Hello");
        _ = Assert.Throws<ArgumentException>(() => writer.AddResource("greeting", "hello"));

        var run = Run(Provider, "Greeting = Hello\ngreeting = hello", new Dictionary<string, string>());

        var diagnostic = Assert.Single(run.Result.Diagnostics);
        Assert.Equal("AXRG0006", diagnostic.Id);
        Assert.Equal(DiagnosticSeverity.Error, diagnostic.Severity);
        Assert.Equal(new LinePositionSpan(new LinePosition(1, 0), new LinePosition(1, 8)), diagnostic.Location.GetLineSpan().Span);
        var generated = Assert.Single(run.Result.GeneratedSources).SourceText.ToString();
        Assert.Contains("public string Greeting(", generated, StringComparison.Ordinal);
        Assert.DoesNotContain("public string greeting(", generated, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("int a, string")]
    [InlineData("[System.Obsolete] int")]
    [InlineData("0:N2")]
    [InlineData("int //")]
    [InlineData("int /*")]
    [InlineData("List<int")]
    [InlineData("System.\u2028#if ALT\u2028Version\u2028#else\u2028String\u2028#endif\u2028[]")]
    [InlineData("int*")]
    [InlineData("delegate*<void>")]
    [InlineData("System.Collections.Generic.List<>")]
    [InlineData("int[2]")]
    [InlineData("ReadOnlySpan<char>?")]
    [InlineData("global::System.ReadOnlySpan<char>?")]
    [InlineData("System.ReadOnlySpan<char>?")]
    [InlineData("System.ReadOnlySpan< char >?")]
    [InlineData("ReadOnlySpan <char>?")]
    [InlineData("READONLYSPAN<CHAR>?")]
    [InlineData("global::System.ReadOnlySpan<System.Char>?")]
    [InlineData("System.@ReadOnlySpan<char>?")]
    [InlineData("System.ReadOnlySpan<global::System.Char>?")]
    [InlineData("@System.ReadOnlySpan<@System.@Char>?")]
    public void APlaceholderMustHaveASupportedType(string type)
    {
        ArgumentNullException.ThrowIfNull(type);
        var text = $"Plain = Hello!\nTyped = {{first}} {{second:{type}}}";

        var run = Run(Provider, text, new Dictionary<string, string>());

        var diagnostic = Assert.Single(run.Result.Diagnostics);
        Assert.Equal("AXRG0015", diagnostic.Id);
        Assert.Equal(DiagnosticSeverity.Error, diagnostic.Severity);
        var displayed = type.Replace("\u2028", @"\u2028", StringComparison.Ordinal);
        Assert.Contains($"'{displayed}'", diagnostic.GetMessage(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal);
        Assert.Equal($"{{second:{type}}}", SourceText.From(text).ToString(diagnostic.Location.SourceSpan));
        var generated = Assert.Single(run.Result.GeneratedSources).SourceText.ToString();
        Assert.DoesNotContain("public string Typed(", generated, StringComparison.Ordinal);
        AssertCompiles(run.Compilation);
    }

    [Theory]
    [InlineData("global::System.Version")]
    [InlineData("dynamic")]
    [InlineData("dynamic?")]
    [InlineData("dynamic ?")]
    [InlineData("ref int")]
    [InlineData("System.Collections.Generic.List<int?>")]
    [InlineData("ReadOnlySpan<char>")]
    [InlineData("global::System.ReadOnlySpan<System.Char>")]
    [InlineData("System.@ReadOnlySpan<char>")]
    [InlineData("int[]")]
    [InlineData("(int, string)")]
    public void SupportedPlaceholderTypesCompile(string type)
    {
        var run = Run(Provider, $"Typed = {{value:{type}}}", new Dictionary<string, string>());

        Assert.Empty(run.Result.Diagnostics);
        Assert.Contains("public string Typed(", Assert.Single(run.Result.GeneratedSources).SourceText.ToString(), StringComparison.Ordinal);
        AssertCompiles(run.Compilation);
    }

    [Fact]
    public void AContainingTypeCanHaveAnAttributeOnItsTypeParameter()
    {
        const string providers = """
            namespace App;
            public sealed class Strings;

            [System.AttributeUsage(System.AttributeTargets.GenericParameter)]
            public sealed class MarkAttribute : System.Attribute;

            public partial interface IOuter<[Mark] T>
            {
                [Axiotypic.Localization.Resources.ResourceProvider(typeof(Strings))]
                public partial class Messages;
            }
            """;

        var run = Run(providers, "Welcome=Hello", new Dictionary<string, string>());

        Assert.Empty(run.Result.Diagnostics);
        AssertCompiles(run.Compilation);
    }

    [Fact]
    public void GeneratedSourceEndsLinesWithLineFeeds()
    {
        var run = Run(Provider, Restext, new Dictionary<string, string>());

        Assert.DoesNotContain('\r', Assert.Single(run.Result.GeneratedSources).SourceText.ToString());
    }

    [Fact]
    public void AFileThatCannotBeReadIsDiagnosed()
    {
        var run = Run(Provider, restext: null, new Dictionary<string, string>());

        Assert.Equal("AXRG0001", Assert.Single(run.Result.Diagnostics).Id);
        AssertCompiles(run.Compilation);
    }

    [Fact]
    public void AnUnrelatedEditReusesTheGeneratedSource()
    {
        var token = TestContext.Current.CancellationToken;
        var compilation = CreateCompilation(Provider);
        var driver = CreateDriver(Restext, new Dictionary<string, string>()).RunGenerators(compilation, token);

        var edited = compilation.AddSyntaxTrees(CSharpSyntaxTree.ParseText(
            "[System.ComponentModel.TypeConverter(typeof(object))] class Unrelated;", cancellationToken: token));
        var result = Assert.Single(driver.RunGenerators(edited, token).GetRunResult().Results);

        _ = Assert.Single(result.GeneratedSources);
        Assert.DoesNotContain(
            result.TrackedOutputSteps.SelectMany(static steps => steps.Value).SelectMany(static step => step.Outputs),
            static output => output.Reason is IncrementalStepRunReason.Modified or IncrementalStepRunReason.New);
    }

    private static void AssertCompiles(Compilation compilation)
    {
        Assert.Empty(compilation.GetDiagnostics(TestContext.Current.CancellationToken)
            .Where(static d => d.Severity == DiagnosticSeverity.Error));
    }

    [Fact]
    public void PackagePropsExposeEachProperty()
    {
        var props = XDocument.Load(Path.Combine(AppContext.BaseDirectory, "Axiotypic.Localization.Generators.props"));

        var visible = props.Descendants("CompilerVisibleProperty")
            .Select(static item => (string?)item.Attribute("Include"))
            .Order(StringComparer.Ordinal);

        Assert.Equal<string?>(
            [
                ResourceProviderOptions.AttributeProperty,
                ResourceProviderOptions.BaseProperty,
                ResourceProviderOptions.DiagnosticPrefixProperty,
            ],
            visible);
    }

    private static (Compilation Compilation, GeneratorRunResult Result) Run(
        string providers,
        string? restext,
        IReadOnlyDictionary<string, string> properties,
        string resourcePath = "/src/Strings.restext")
    {
        var driver = CreateDriver(restext, properties, resourcePath).RunGeneratorsAndUpdateCompilation(
            CreateCompilation(providers), out var output, out _, TestContext.Current.CancellationToken);

        return (output, Assert.Single(driver.GetRunResult().Results));
    }

    private static CSharpCompilation CreateCompilation(string providers)
    {
        return CSharpCompilation.Create(
            "Host",
            [
                CSharpSyntaxTree.ParseText(Types, path: "/src/Types.cs"),
                CSharpSyntaxTree.ParseText(providers, path: "/src/Providers.cs"),
            ],
            s_references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));
    }

    private static CSharpGeneratorDriver CreateDriver(
        string? restext, IReadOnlyDictionary<string, string> properties, string resourcePath = "/src/Strings.restext")
    {
        return CSharpGeneratorDriver.Create(
            [new ResourceProviderSourceGenerator().AsSourceGenerator()],
            [new InMemoryText(resourcePath, restext)],
            CSharpParseOptions.Default,
            new BuildProperties(properties),
            new GeneratorDriverOptions(IncrementalGeneratorOutputKind.None, trackIncrementalGeneratorSteps: true));
    }

    // A file that the compiler cannot read has no text.
    private sealed class InMemoryText(string path, string? text) : AdditionalText
    {
        public override string Path { get; } = path;

        public override SourceText? GetText(CancellationToken cancellationToken = default)
            => text is null ? null : SourceText.From(text);
    }

    private sealed class BuildProperties(IReadOnlyDictionary<string, string> values) : AnalyzerConfigOptionsProvider
    {
        private static readonly Options s_none = new(new Dictionary<string, string>());

        public override AnalyzerConfigOptions GlobalOptions { get; } = new Options(values);

        public override AnalyzerConfigOptions GetOptions(SyntaxTree tree) => s_none;

        public override AnalyzerConfigOptions GetOptions(AdditionalText textFile) => s_none;

        private sealed class Options(IReadOnlyDictionary<string, string> values) : AnalyzerConfigOptions
        {
            public override bool TryGetValue(string key, [NotNullWhen(true)] out string? value)
            {
                return values.TryGetValue(key, out value);
            }
        }
    }
}
