// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Localization.Generators.Resources;
using Axiotypic.Localization.Generators.Resources.Parsing;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;

namespace Axiotypic.Localization.Generators.Tests.Resources;

public sealed class ResourceProviderEmitterTests
{
    [Fact]
    public void Emit_WithWrappedSingleObjectHole()
    {
        const string key = "Key";
        const string holeText = "{object:object}";
        const string value = $"Leading text {holeText} trailing text";
        const string line = $"{key} = {value}";
        List<Diagnostic> diagnostics = [];

        var text = SourceText.From(line).Lines[0];

        var result = ResourceValueParser.TryParseLine(text, "path", diagnostics.Add, out var item);

        Assert.True(result);
        Assert.NotNull(item);
        Assert.Empty(diagnostics);

        var model = new ResourceProviderInformation
        {
            ProviderName = "ResourceProvider",
            ResourcesFullyQualifiedName = "Strings",
            ProviderNamespace = "Axiotypic.Localization.Functional.Tests",
            ProviderAccessibility = "public"
        };

        var source = ResourceProviderEmitter.Emit(model, [item]);

        AssertSnapshot(source);
    }

    [Fact]
    public void Emit_WithConstantText()
    {
        const string line = "Key = Value";
        List<Diagnostic> diagnostics = [];

        var text = SourceText.From(line).Lines[0];

        var result = ResourceValueParser.TryParseLine(text, "path", diagnostics.Add, out var item);

        Assert.True(result);
        Assert.NotNull(item);
        Assert.Empty(diagnostics);

        var model = new ResourceProviderInformation
        {
            ProviderName = "ResourceProvider",
            ResourcesFullyQualifiedName = "Strings",
            ProviderNamespace = "Axiotypic.Localization.Functional.Tests",
            ProviderAccessibility = "public"
        };

        var source = ResourceProviderEmitter.Emit(model, [item]);

        AssertSnapshot(source);
    }

    [Fact]
    public void Emit_WithTwoHolesOfSameKey_Untyped()
    {
        const string line = "Key = Something {0} something {1} something {0} something {1} again";
        List<Diagnostic> diagnostics = [];
        var text = SourceText.From(line).Lines[0];
        var result = ResourceValueParser.TryParseLine(text, "path", diagnostics.Add, out var item);

        Assert.True(result);
        Assert.NotNull(item);
        Assert.Empty(diagnostics);

        var model = new ResourceProviderInformation
        {
            ProviderName = "ResourceProvider",
            ResourcesFullyQualifiedName = "Strings",
            ProviderNamespace = "Axiotypic.Localization.Functional.Tests",
            ProviderAccessibility = "public"
        };

        var source = ResourceProviderEmitter.Emit(model, [item]);

        AssertSnapshot(source);
    }

    private static void AssertSnapshot(string source, [System.Runtime.CompilerServices.CallerMemberName] string name = "")
    {
        var expected = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Snapshots", name + ".txt"));
        Assert.Equal(expected.TrimEnd(), source.TrimEnd(), ignoreLineEndingDifferences: true);
    }
}
