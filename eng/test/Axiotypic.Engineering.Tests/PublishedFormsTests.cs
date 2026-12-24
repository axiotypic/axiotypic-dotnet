// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Engineering.Tests;

public sealed class PublishedFormsTests
{
    [Theory]
    [InlineData("Labels checked: 2\n", "Labels checked: 2\n")]
    [InlineData("First\r\nLabels checked: 2\r\n", "First\nLabels checked: 2\n")]
    public void AcceptsTheSameOutputWithAnyLineEnds(string ordinary, string browser)
    {
        PublishedForms.CheckOutput("Labels.Tests", "Browser", ordinary, browser);
    }

    [Theory]
    [InlineData("Labels checked: 2\n", "Labels checked: 1\n", "Labels.Tests (Trimmed) printed:\nLabels checked: 1")]
    [InlineData("Labels checked: 2\n", "", "Labels.Tests (Trimmed) printed:")]
    [InlineData("Labels checked: 2\n", "Labels\rchecked: 2\n", "Labels.Tests (Trimmed) printed:")]
    [InlineData("", "", "Labels.Tests must print its results")]
    [InlineData("\n", "\n", "Labels.Tests must print its results")]
    public void RejectsOutputThatDiffersOrProvesNothing(string ordinary, string trimmed, string reason)
    {
        Rejected.With(reason, () => PublishedForms.CheckOutput("Labels.Tests", "Trimmed", ordinary, trimmed));
    }

    [Fact]
    public void AcceptsMissingFSharpMetadata()
    {
        PublishedForms.CheckWarnings(
            "Labels.Tests",
            "Trimmed",
            [
                Missing("FSharpSignatureInfo.FSharp.Core", "FSharp.Core"),
                Missing("FSharpOptimizationDataB.FSharp.Core", "FSharp.Core"),
                Missing("FSharpSignatureCompressedData.Labels.Tests", "Labels.Tests"),
                "warning NU1901: Another check decides about this one.",
            ]);
    }

    [Theory]
    [InlineData("Labels.txt", "Labels")]
    [InlineData("FSharpSignatureInfo.txt", "Labels")]
    [InlineData("FSharpLabels.FSharp.Core", "FSharp.Core")]
    public void RejectsAnyOtherMissingResource(string resource, string assembly)
    {
        Rejected.With(
            $"Labels.Tests (Trimmed) gave a trim warning: {Missing(resource, assembly)}",
            () => PublishedForms.CheckWarnings(
                "Labels.Tests", "Trimmed", [Missing("FSharpSignatureInfo.FSharp.Core", "FSharp.Core"), Missing(resource, assembly)]));
    }

    [Fact]
    public void ListsTheSizeOfEachForm()
    {
        var summary = PublishedForms.Summarize(
            "widgets", FormCheck.Trimming, [new("Labels.Tests", [84_930_000, 20_000_000, 1_260_000])]);

        Assert.StartsWith("### Published sizes: widgets, ", summary, StringComparison.Ordinal);
        Assert.EndsWith(
            "| Consumer | Ordinary | Trimmed | Native AOT |\n" +
            "| --- | ---: | ---: | ---: |\n" +
            "| Labels.Tests | 84.9 MB | 20.0 MB | 1.3 MB |\n",
            summary,
            StringComparison.Ordinal);
    }

    private static string Missing(string resource, string assembly)
    {
        return $"ILLink.Substitutions.xml in {assembly}(4,6): warning IL2040: {assembly}: " +
            $"Could not find embedded resource '{resource}' to remove in assembly '{assembly}'.";
    }
}
