// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Engineering.Tests;

public sealed class PublishedFormsTests
{
    [Fact]
    public void AcceptsTheSameOutput()
    {
        PublishedForms.CheckOutput("Labels.Tests", "Trimmed", "Labels checked: 2\n", "Labels checked: 2\n");
    }

    [Theory]
    [InlineData("Labels checked: 2\n", "Labels checked: 1\n", "Labels.Tests (Trimmed) printed:\nLabels checked: 1")]
    [InlineData("Labels checked: 2\n", "", "Labels.Tests (Trimmed) printed:")]
    [InlineData("", "", "Labels.Tests must print its results")]
    [InlineData("\n", "\n", "Labels.Tests must print its results")]
    public void RejectsOutputThatDiffersOrProvesNothing(string ordinary, string trimmed, string reason)
    {
        Rejected.With(reason, () => PublishedForms.CheckOutput("Labels.Tests", "Trimmed", ordinary, trimmed));
    }

    [Fact]
    public void ListsTheSizeOfEachForm()
    {
        var summary = PublishedForms.Summarize("widgets", [new("Labels.Tests", [84_930_000, 20_000_000, 1_260_000])]);

        Assert.StartsWith("### Published sizes: widgets, ", summary, StringComparison.Ordinal);
        Assert.EndsWith(
            "| Consumer | Ordinary | Trimmed | Native AOT |\n" +
            "| --- | ---: | ---: | ---: |\n" +
            "| Labels.Tests | 84.9 MB | 20.0 MB | 1.3 MB |\n",
            summary,
            StringComparison.Ordinal);
    }
}
