// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Localization.Generators.Resources;
using Axiotypic.Localization.Generators.Resources.Parsing;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;

namespace Axiotypic.Localization.Generators.Tests.Resources;

public sealed class ResourceParsingRegressionTests
{
    [Theory]
    [InlineData(@"Key = {0\u0000}", "AXRG0012")]
    [InlineData(@"Key = {bad\nname}", "AXRG0012")]
    [InlineData(@"Key = {name:bad\rtype}", "AXRG0015")]
    public void MalformedEscapedPlaceholdersCannotInsertControlsIntoDiagnostics(string source, string id)
    {
        var text = SourceText.From(source);
        List<Diagnostic> diagnostics = [];

        Assert.False(ResourceValueParser.TryParseLine(text.Lines[0], "test.restext", diagnostics.Add, out _));

        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal(id, diagnostic.Id);
        Assert.DoesNotContain(diagnostic.GetMessage(System.Globalization.CultureInfo.InvariantCulture), char.IsControl);
    }

    [Theory]
    [InlineData(@"Key = \n\u007b\u007d", @"\u007b\u007d")]
    [InlineData(@"Key = \u0041{}", "{}")]
    [InlineData(@"Key = \t{na\u006de:}", @"{na\u006de:}")]
    public void DiagnosticsCoverTheOriginalEscapeSequences(string source, string badHole)
    {
        var text = SourceText.From(source);
        List<Diagnostic> diagnostics = [];

        Assert.False(ResourceValueParser.TryParseLine(text.Lines[0], "test.restext", diagnostics.Add, out _));

        var location = Assert.Single(diagnostics).Location;
        Assert.Equal(badHole, text.ToString(location.SourceSpan));
        Assert.Equal(text.Lines.GetLinePositionSpan(location.SourceSpan), location.GetLineSpan().Span);
    }

    [Fact]
    public void ATypeConflictIsReportedEvenAfterAnEarlierError()
    {
        var text = SourceText.From("Key = {} {Name:int} {name:string}");
        List<Diagnostic> diagnostics = [];

        Assert.False(ResourceValueParser.TryParseLine(text.Lines[0], "test.restext", diagnostics.Add, out var item));

        Assert.Null(item);
        Assert.Equal<string>(["AXRG0003", "AXRG0009"], diagnostics.Select(static d => d.Id));
        Assert.Equal("{name:string}", text.ToString(diagnostics[1].Location.SourceSpan));
    }

    [Theory]
    [InlineData("Link = https://example.org/?page={Page}")]
    [InlineData("Link=={Page}=")]
    [InlineData("Link = a=b = {Page}")]
    public void AnEqualsSignAfterTheFirstIsPartOfTheValue(string source)
    {
        List<Diagnostic> diagnostics = [];

        Assert.True(ResourceValueParser.TryParseLine(
            SourceText.From(source).Lines[0], "test.restext", diagnostics.Add, out var item));

        Assert.Empty(diagnostics);
        Assert.NotNull(item);
        Assert.Equal("Link", item.Key);
        Assert.Equal("Page", Assert.Single(item.Holes).TokenName);
    }

    [Fact]
    public void AMistakeAfterASecondEqualsSignIsDiagnosedWhereItIs()
    {
        const string source = "Link = https://example.org/?page={}";
        List<Diagnostic> diagnostics = [];

        Assert.False(ResourceValueParser.TryParseLine(
            SourceText.From(source).Lines[0], "test.restext", diagnostics.Add, out _));

        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal("AXRG0003", diagnostic.Id);
        Assert.Equal(source.IndexOf("{}", StringComparison.Ordinal), diagnostic.Location.SourceSpan.Start);
    }

    [Fact]
    public void APlaceholderWithoutANameIsDiagnosed()
    {
        const string value = "Total {:int}";
        List<Diagnostic> diagnostics = [];

        Assert.False(ResourceValueParser.TryParseValue(
            value, "test.restext", SourceText.From(value).Lines[0], 0, diagnostics.Add, out _));

        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal("AXRG0004", diagnostic.Id);
        Assert.Equal("{:int}", value.Substring(diagnostic.Location.SourceSpan.Start, diagnostic.Location.SourceSpan.Length));
    }

    [Theory]
    [InlineData("int")]
    [InlineData("INT")]
    [InlineData("DateTime")]
    [InlineData("datetime")]
    public void TypeConstraintsLookupIsCaseInsensitive(string typeName)
    {
        Assert.True(TypeConstraints.Lookup.ContainsKey(typeName));
    }

    [Theory]
    [InlineData("{{literal}} {Name}", "Name")]
    [InlineData("{{{Name}}}", "Name")]
    [InlineData("{{literal}} {class}", "class")]
    [InlineData("{{literal}} {0}", "0")]
    public void EscapedBracesAreNotParametersAndRawNamesArePreserved(string value, string tokenName)
    {
        var text = SourceText.From(value).Lines[0];
        List<Diagnostic> diagnostics = [];
        Assert.True(ResourceValueParser.TryParseValue(value, "test.restext", text, 0, diagnostics.Add, out var holes));
        Assert.Empty(diagnostics);
        Assert.Equal(tokenName, Assert.Single(holes).TokenName);
    }

    [Theory]
    [InlineData("# comment")]
    [InlineData("   # comment = with = equals")]
    [InlineData("; comment")]
    [InlineData("\t; comment = {unclosed")]
    [InlineData("   ")]
    public void CommentAndBlankLinesAreIgnoredWithoutDiagnostics(string rawLine)
    {
        var line = SourceText.From(rawLine).Lines[0];
        List<Diagnostic> diagnostics = [];
        Assert.False(ResourceValueParser.TryParseLine(line, "test.restext", diagnostics.Add, out var item));
        Assert.Null(item);
        Assert.Empty(diagnostics);
    }

    [Theory]
    [InlineData("= value")]
    [InlineData("123 = value")]
    [InlineData("my-key = value")]
    [InlineData("my.key = value")]
    [InlineData("class = value")]
    [InlineData("Default = value")]
    [InlineData("ResourceManager = value")]
    public void InvalidResourceKeyEmitsInvalidKeyDiagnostic(string rawLine)
    {
        var line = SourceText.From(rawLine).Lines[0];
        List<Diagnostic> diagnostics = [];
        Assert.False(ResourceValueParser.TryParseLine(line, "test.restext", diagnostics.Add, out var item));
        Assert.Null(item);
        Assert.Equal(Diagnostics.Default.InvalidKeyDiagnosticId, Assert.Single(diagnostics).Id);
    }

    [Theory]
    [InlineData("Hello {Name")]
    [InlineData("Hello {")]
    [InlineData("Hello {a {b}")]
    public void UnclosedHoleEmitsDiagnostic(string value)
    {
        var line = SourceText.From(value).Lines[0];
        List<Diagnostic> diagnostics = [];
        Assert.False(ResourceValueParser.TryParseValue(value, "test.restext", line, 0, diagnostics.Add, out var holes));
        Assert.Empty(holes);
        Assert.Contains(diagnostics, d => d.Id == Diagnostics.Default.UnclosedHoleDiagnosticId);
    }

    [Theory]
    [InlineData("Hello } world")]
    [InlineData("Hello {Name} }")]
    public void UnescapedClosingBraceEmitsDiagnostic(string value)
    {
        var line = SourceText.From(value).Lines[0];
        List<Diagnostic> diagnostics = [];
        Assert.False(ResourceValueParser.TryParseValue(value, "test.restext", line, 0, diagnostics.Add, out var holes));
        Assert.Empty(holes);
        Assert.Equal(Diagnostics.Default.UnescapedClosingBraceDiagnosticId, Assert.Single(diagnostics).Id);
    }

    [Fact]
    public void EscapedClosingBraceWithoutHolesSucceeds()
    {
        const string value = "Hello }} world";
        var line = SourceText.From(value).Lines[0];
        List<Diagnostic> diagnostics = [];
        Assert.True(ResourceValueParser.TryParseValue(value, "test.restext", line, 0, diagnostics.Add, out var holes));
        Assert.Empty(diagnostics);
        Assert.Empty(holes);
    }

    [Theory]
    [InlineData("Hello {-1}")]
    [InlineData("Hello {+0}")]
    [InlineData("Hello { 0 }")]
    [InlineData("Hello {foo-bar}")]
    [InlineData("Hello {1abc}")]
    public void InvalidHoleNameEmitsDiagnostic(string value)
    {
        var line = SourceText.From(value).Lines[0];
        List<Diagnostic> diagnostics = [];
        Assert.False(ResourceValueParser.TryParseValue(value, "test.restext", line, 0, diagnostics.Add, out var holes));
        Assert.Empty(holes);
        Assert.Equal(Diagnostics.Default.InvalidHoleNameDiagnosticId, Assert.Single(diagnostics).Id);
    }

    [Fact]
    public void DuplicateHoleTypesAreComparedCaseInsensitively()
    {
        const string value = "Count {0:int} and {0:INT}";
        var line = SourceText.From(value).Lines[0];
        List<Diagnostic> diagnostics = [];
        Assert.True(ResourceValueParser.TryParseValue(value, "test.restext", line, 0, diagnostics.Add, out var holes));
        Assert.Empty(diagnostics);
        var parameter = Assert.Single(holes);
        Assert.Equal("int", parameter.Type);
        Assert.Equal("0", parameter.TokenName);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    [InlineData(256)]
    public void RepeatedParametersKeepTheirFirstPositionAndAllDistinctSpellings(int count)
    {
        var names = Enumerable.Range(0, count).Select(static i => $"p{i}").ToArray();
        var value = string.Concat(names.Select(static name => $"{{{name}:int}}"))
            + "{P0:INT} {@p0:int} {P0:int} " + $"{{{names[^1]}:int}}";
        var line = SourceText.From(value).Lines[0];
        List<Diagnostic> diagnostics = [];

        Assert.True(ResourceValueParser.TryParseValue(value, "test.restext", line, 0, diagnostics.Add, out var holes));

        Assert.Empty(diagnostics);
        Assert.Equal(names, holes.Select(static h => h.Name));
        Assert.Equal("p0", holes[0].TokenName);
        Assert.Equal<string>(["P0", "@p0"], holes[0].Aliases);
    }

    [Theory]
    [InlineData("p0")]
    [InlineData("p4")]
    [InlineData("p5")]
    public void TypeConflictsAreReportedForParametersAddedBeforeAndAfterIndexing(string name)
    {
        var conflict = $"{{{name}:int}}";
        var value = "{p0}{p1}{p2}{p3}{p4}{p5}" + conflict;
        var line = SourceText.From(value).Lines[0];
        List<Diagnostic> diagnostics = [];

        Assert.False(ResourceValueParser.TryParseValue(value, "test.restext", line, 0, diagnostics.Add, out var holes));

        Assert.Empty(holes);
        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal("AXRG0009", diagnostic.Id);
        Assert.Equal(conflict, line.Text!.ToString(diagnostic.Location.SourceSpan));
    }

    [Fact]
    public void GeneratorHandlesGlobalNamespaceNamespaceQualifiedHintsAndMetadataStringsType()
    {
        const string source = """
            using System;

            namespace Axiotypic.Localization.Resources
            {
                [AttributeUsage(AttributeTargets.Class)]
                public sealed class ResourceProviderAttribute(Type resource) : Attribute
                {
                    public Type Resource { get; } = resource;
                }

                public abstract class PackagedLocalizedResourceProvider
                {
                    protected System.Globalization.CultureInfo? LookupCulture { get; set; }
                    protected System.Globalization.CultureInfo PresentationCulture { get; set; } = System.Globalization.CultureInfo.InvariantCulture;
                    protected abstract System.Resources.ResourceManager ResourceManager { get; }
                    protected string GetString(string name, System.Globalization.CultureInfo? culture = null) => name;
                }
            }

            [Axiotypic.Localization.Resources.ResourceProvider(typeof(object))]
            public partial class GlobalMetadataProvider;

            namespace First
            {
                public sealed class Strings;

                [Axiotypic.Localization.Resources.ResourceProvider(typeof(Strings))]
                public partial class MyProvider;
            }

            namespace Second
            {
                public sealed class Strings;

                [Axiotypic.Localization.Resources.ResourceProvider(typeof(Strings))]
                public partial class MyProvider;

                public partial class Outer
                {
                    [Axiotypic.Localization.Resources.ResourceProvider(typeof(Strings))]
                    public partial class MyProvider;
                }
            }
            """;

        var cancellationToken = TestContext.Current.CancellationToken;
        var tree = Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree.ParseText(
            source, path: "/src/Providers.cs", cancellationToken: cancellationToken);
        var compilation = Microsoft.CodeAnalysis.CSharp.CSharpCompilation.Create(
            "TestAssembly",
            [tree],
            [
                MetadataReference.CreateFromFile(typeof(object).Assembly.Location),
                MetadataReference.CreateFromFile(typeof(System.Resources.ResourceManager).Assembly.Location),
            ],
            new Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

        var driver = Microsoft.CodeAnalysis.CSharp.CSharpGeneratorDriver.Create(new ResourceProviderSourceGenerator());
        _ = driver.RunGeneratorsAndUpdateCompilation(compilation, out var updatedCompilation, out var diagnostics, cancellationToken);

        Assert.Contains(diagnostics, d => d.Id == Diagnostics.Default.ResourceFileNotFoundDiagnosticId);
        Assert.DoesNotContain(diagnostics, d => d.Severity == DiagnosticSeverity.Error);

        var generatedTrees = updatedCompilation.SyntaxTrees.Skip(1).ToArray();
        Assert.Equal(4, generatedTrees.Length);
        Assert.Contains(generatedTrees, t => Path.GetFileName(t.FilePath) == "GlobalMetadataProvider.g.cs" && !t.ToString().Contains("namespace ", StringComparison.Ordinal));
        Assert.Contains(generatedTrees, t => Path.GetFileName(t.FilePath) == "First.MyProvider.g.cs");
        Assert.Contains(generatedTrees, t => Path.GetFileName(t.FilePath) == "Second.MyProvider.g.cs");
        Assert.Contains(generatedTrees, t => Path.GetFileName(t.FilePath) == "Second.Outer+MyProvider.g.cs");
        Assert.Empty(updatedCompilation.GetDiagnostics(TestContext.Current.CancellationToken).Where(d => d.Severity == DiagnosticSeverity.Error));
    }

    [Fact]
    public void DiagnosticTextSpanMatchesHoleOffsetsAndNullableBclAndAtPrefixedHolesResolve()
    {
        const string source = "First = ok\nSecond = Hello {bad:}!";
        var secondLine = SourceText.From(source).Lines[1];
        List<Diagnostic> diagnostics = [];

        Assert.False(ResourceValueParser.TryParseLine(secondLine, "test.restext", diagnostics.Add, out _));
        var diag = Assert.Single(diagnostics);
        var holeOffsetInLine = secondLine.ToString().IndexOf("{bad:}", StringComparison.Ordinal);
        Assert.Equal(secondLine.Start + holeOffsetInLine, diag.Location.SourceSpan.Start);
        Assert.Equal("{bad:}".Length, diag.Location.SourceSpan.Length);
        Assert.Equal(holeOffsetInLine + "{bad:}".Length, diag.Location.GetLineSpan().EndLinePosition.Character);

        var validLine = SourceText.From("Typed = {@foo} / {foo} / {@cultureInfo} / {d:DateOnly?} / {g:Guid?}").Lines[0];
        diagnostics.Clear();
        Assert.True(ResourceValueParser.TryParseLine(validLine, "test.restext", diagnostics.Add, out var item));
        Assert.Empty(diagnostics);
        Assert.NotNull(item);

        var parameters = item.Holes.Select(ParameterDefinition.FromHole).ToArray();
        Assert.Equal(4, parameters.Length);
        Assert.Equal("foo", parameters[0].Name);
        Assert.Equal("cultureInfo", parameters[1].Name);
        Assert.Equal("global::System.DateOnly?", parameters[2].Type);
        Assert.Equal("global::System.Guid?", parameters[3].Type);
    }
}
