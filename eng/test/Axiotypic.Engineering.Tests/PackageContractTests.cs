// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Engineering.Tests;

/// <summary>A contract must be complete, and a mistake in it must not turn off a check.</summary>
[Trait("Tier", "Functional")]
public sealed class PackageContractTests : IDisposable
{
    private readonly TemporaryDirectory _directory = new();
    private readonly Checkout _checkout;
    private readonly string _contract;

    public PackageContractTests()
    {
        _checkout = new SampleRepository(_directory.Path).Checkout;
        _contract = _checkout.PathTo("widgets", "eng", PackageContract.FileName);
    }

    public void Dispose()
    {
        _directory.Dispose();
    }

    [Fact]
    public void ReadsEachSample()
    {
        Assert.Equal(["gadgets", "starter", "widgets"], PackageFamilies.List(_checkout));

        var starter = PackageContract.Read(_checkout, "starter");
        Assert.Equal(("1.0.0", "1.1.0"), (starter.Baseline, starter.Candidate));
        Assert.Empty(starter.Settings.FailingBuilds);
        Assert.Empty(starter.Skipped);

        var widgets = PackageContract.Read(_checkout, "widgets");
        Assert.Equal(["Axiotypic.Widgets", "Axiotypic.Widgets.Drafts"], widgets.ExpectedGraph("Drafts.Tests"));
        Assert.Equal("1.1.0", widgets.Versions["axiotypic.widgets"]);
        Assert.Equal("Labels.Tests", Assert.Single(widgets.Settings.FailingBuilds).Consumer);
    }

    [Theory]
    [InlineData("\"fixtures\": ", "\"fixture\": ", "widgets/eng/PackageContract.jsonc is not valid.")]
    [InlineData("\"test/Fixtures\"", "\"test/Missing\"", "widgets has no fixtures in test/Missing.")]
    [InlineData("\"baseline\": \"v1.0.0\",", "", "widgets/eng/PackageContract.jsonc is not valid.")]
    [InlineData("\"baseline\": \"v1.0.0\",", "\"baseline\": null,", "widgets/eng/PackageContract.jsonc is not valid.")]
    [InlineData("\"v1.0.0\"", "\"1.0.0\"", "The baseline of widgets, '1.0.0', is not a release tag.")]
    [InlineData("\"files\": { \"Axiotypic.Widgets\"", "\"files\": { \"Axiotypic.Widget\"", "files names packages with no contract: Axiotypic.Widget.")]
    [InlineData("\"consumer\": \"Labels.Tests\"", "\"consumer\": \"Label.Tests\"", "failingBuilds names no consumer Label.Tests.")]
    [InlineData("\"trimmedConsumers\": [\"Labels.Tests\"]", "\"trimmedConsumers\": [\"Label.Tests\"]", "trimmedConsumers names no consumer Label.Tests.")]
    [InlineData("\"browserConsumers\": [\"Labels.Tests\"]", "\"browserConsumers\": [\"Label.Tests\"]", "browserConsumers names no consumer Label.Tests.")]
    [InlineData("\"trimmedConsumers\": ", "\"trimmedConsumer\": ", "widgets/eng/PackageContract.jsonc is not valid.")]
    [InlineData("\"property\": \"CheckCountType\"", "\"property\": \"\"", "Each of the failingBuilds of widgets must set property and error.")]
    [InlineData("\"error CS1503:.*'string' to 'int'\"", "\" \"", "Each of the failingBuilds of widgets must set property and error.")]
    [InlineData("[\"Axiotypic.Widgets\", \"Axiotypic.Widgets.Drafts\"]", "[]", "releaseOrder of widgets must name a package.")]
    [InlineData("\"error\": ", "\"errors\": ", "widgets/eng/PackageContract.jsonc is not valid.")]
    [InlineData("\"Labels.Tests\": [],", "", "Every consumer of widgets must have a contract, and every contract a consumer.")]
    [InlineData("\"Labels.Tests\": [],", "\"Drafts.Tests\": [],", "widgets/eng/PackageContract.jsonc is not valid.")]
    [InlineData("[\"Axiotypic.Widgets\", \"Axiotypic.Widgets.Drafts\"]", "[\"Axiotypic.Widgets\"]", "releaseOrder must list each package of widgets once.")]
    public void RejectsAMistake(string original, string replacement, string reason)
    {
        SampleRepository.Replace(_contract, original, replacement);

        Rejected.With(reason, () => PackageContract.Read(_checkout, "widgets"));
    }

    [Fact]
    public void NamesASettingThatItDoesNotKnow()
    {
        SampleRepository.Replace(_contract, "\"fixtures\": ", "\"fixture\": ");

        var exception = Assert.Throws<CheckFailedException>(() => PackageContract.Read(_checkout, "widgets"));

        Assert.Contains("'fixture'", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void RejectsAPackageWithoutALibrary()
    {
        SampleRepository.Replace(_contract, "Axiotypic.Widgets.Drafts", "Axiotypic.Widgets.Draft");

        Rejected.With("widgets has no library named Axiotypic.Widgets.Draft.", () => PackageContract.Read(_checkout, "widgets"));
    }

    /// <summary>A library in development can wait for its contract. A published one cannot.</summary>
    [Fact]
    public void RequiresAContractForEachPublishedLibrary()
    {
        SampleRepository.Replace(
            _contract, "[\"Axiotypic.Widgets\", \"Axiotypic.Widgets.Drafts\"]", "[\"Axiotypic.Widgets\"]");
        SampleRepository.Replace(_contract, "\"Axiotypic.Widgets.Drafts\": [\"Axiotypic.Widgets\"]", "");

        Assert.Equal(["Axiotypic.Widgets.Drafts"], PackageContract.Read(_checkout, "widgets").Skipped);

        var project = _checkout.PathTo("widgets", "src", "Axiotypic.Widgets.Drafts", "Axiotypic.Widgets.Drafts.csproj");
        SampleRepository.Replace(project, "<IsPackable>false</IsPackable>", "");
        Rejected.With(
            "Axiotypic.Widgets.Drafts is published, so it must have a contract.",
            () => PackageContract.Read(_checkout, "widgets"));
    }

    [Fact]
    public void RequiresTheSharedVersionInEveryPin()
    {
        var pins = _checkout.PathTo("widgets", "test", "PackageConsumers", "Directory.Packages.props");
        SampleRepository.Replace(pins, "Include=\"Axiotypic.Widgets\" Version=\"$(AxiotypicVersion)\"", "Include=\"Axiotypic.Widgets\" Version=\"1.0.0\"");

        Rejected.With("Pin Axiotypic.Widgets to $(AxiotypicVersion)", () => PackageContract.Read(_checkout, "widgets"));
    }
}
