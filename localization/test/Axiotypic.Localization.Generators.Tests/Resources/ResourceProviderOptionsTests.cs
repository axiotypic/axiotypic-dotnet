// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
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
    [InlineData("Messages")]
    [InlineData("GetString")]
    [InlineData("GetStream")]
    [InlineData("GetFormattedString")]
    [InlineData("s_stringsResourceManager")]
    public void AConflictingKeyIsDiagnosedAndOtherKeysStillCompile(string key)
    {
        const string providers = """
            namespace App;
            public sealed class Strings;

            [Axiotypic.Localization.Resources.ResourceProvider(typeof(Strings))]
            public partial class @Messages;
            """;
        var text = $"Plain = Hello!\n  {key} = {{name:string}}";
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
        string restext,
        IReadOnlyDictionary<string, string> properties,
        string resourcePath = "/src/Strings.restext")
    {
        var parseOptions = CSharpParseOptions.Default;
        var compilation = CSharpCompilation.Create(
            "Host",
            [
                CSharpSyntaxTree.ParseText(Types, parseOptions, path: "/src/Types.cs"),
                CSharpSyntaxTree.ParseText(providers, parseOptions, path: "/src/Providers.cs"),
            ],
            s_references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));

        var driver = CSharpGeneratorDriver.Create(
                [new ResourceProviderSourceGenerator().AsSourceGenerator()],
                [new InMemoryText(resourcePath, restext)],
                parseOptions,
                new BuildProperties(properties))
            .RunGeneratorsAndUpdateCompilation(compilation, out var output, out _, TestContext.Current.CancellationToken);

        return (output, Assert.Single(driver.GetRunResult().Results));
    }

    private sealed class InMemoryText(string path, string text) : AdditionalText
    {
        public override string Path { get; } = path;

        public override SourceText GetText(CancellationToken cancellationToken = default) => SourceText.From(text);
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
