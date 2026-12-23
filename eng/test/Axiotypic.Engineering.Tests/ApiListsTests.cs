// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Engineering.Tests;

[Trait("Tier", "Functional")]
public sealed class ApiListsTests : IDisposable
{
    private const string Header = "#nullable enable";

    private readonly TemporaryDirectory _directory = new();
    private readonly Checkout _checkout;

    public ApiListsTests()
    {
        _checkout = new(_directory.Path);
    }

    public void Dispose()
    {
        _directory.Dispose();
    }

    /// <summary>
    /// A release ships the API changes of every library that it publishes, and leaves a draft API alone. The value that
    /// counts is the one that MSBuild gives a Release build, whatever the project file says on its face.
    /// </summary>
    [Fact]
    public void ShipsOnlyTheLibrariesThatAReleasePublishes()
    {
        var published = new Dictionary<string, string>
        {
            ["Axiotypic.Values"] = "",
            ["Axiotypic.Values.DebugOnly"] = "<IsPackable Condition=\"'$(Configuration)' == 'Debug'\">false</IsPackable>",
            ["Axiotypic.Values.Primitives"] = "<IsPackable>true</IsPackable>",
        };
        var drafts = new Dictionary<string, string>
        {
            ["Axiotypic.Values.Draft"] = "<IsPackable>false</IsPackable>",
            ["Axiotypic.Values.DraftByProperty"] = "<Publish>false</Publish><IsPackable>$(Publish)</IsPackable>",
        };
        foreach (var (library, properties) in published)
        {
            AddLibrary(library, properties, shipped: [], unshipped: [""]);
        }

        foreach (var (library, properties) in drafts)
        {
            AddLibrary(library, properties, shipped: [], unshipped: ["", $"{library}.Example"]);
        }

        ApiLists.CheckShipped(_checkout);
        Assert.Empty(ApiLists.Ship(_checkout));

        foreach (var library in published.Keys)
        {
            File.AppendAllLines(ListPath(library, "Unshipped"), [$"{library}.Example"]);
        }

        var exception = Assert.Throws<CheckFailedException>(() => ApiLists.CheckShipped(_checkout));
        Assert.EndsWith(
            "to ship the API changes in Axiotypic.Values, Axiotypic.Values.DebugOnly, Axiotypic.Values.Primitives.",
            exception.Message,
            StringComparison.Ordinal);

        Assert.Equal(published.Keys.Select(library => (library, 1)), ApiLists.Ship(_checkout));
        ApiLists.CheckShipped(_checkout);
        Assert.All(published.Keys, library => AssertLists(library, [$"{library}.Example"], []));
        Assert.All(drafts.Keys, library => AssertLists(library, [], ["", $"{library}.Example"]));
    }

    [Fact]
    public void AddsAndRemovesApisInTheAnalyzersOrder()
    {
        AddLibrary(
            "Axiotypic.Values",
            "",
            shipped: ["Axiotypic.B", "Axiotypic.a", "Axiotypic.Old"],
            unshipped: ["Axiotypic.c", "*REMOVED*Axiotypic.Old", "Axiotypic.A"]);

        Assert.Equal([("Axiotypic.Values", 3)], ApiLists.Ship(_checkout));

        AssertLists("Axiotypic.Values", ["Axiotypic.A", "Axiotypic.a", "Axiotypic.B", "Axiotypic.c"], []);
    }

    [Fact]
    public void RejectsTheRemovalOfAnApiThatWasNeverShipped()
    {
        AddLibrary("Axiotypic.Values", "", shipped: ["Axiotypic.A"], unshipped: ["*REMOVED*Axiotypic.B"]);

        var exception = Assert.Throws<CheckFailedException>(() => ApiLists.Ship(_checkout));

        Assert.EndsWith("does not list: *REMOVED*Axiotypic.B", exception.Message, StringComparison.Ordinal);
        AssertLists("Axiotypic.Values", ["Axiotypic.A"], ["*REMOVED*Axiotypic.B"]);
    }

    [Fact]
    public void RejectsACheckoutWithoutLists()
    {
        Rejected.With("No library has public API baselines.", () => ApiLists.Ship(_checkout));
    }

    private void AddLibrary(string library, string properties, string[] shipped, string[] unshipped)
    {
        _directory.Write(
            $"values/src/{library}/{library}.csproj",
            $"<Project><PropertyGroup>{properties}</PropertyGroup></Project>");
        File.WriteAllLines(ListPath(library, "Shipped"), [Header, .. shipped]);
        File.WriteAllLines(ListPath(library, "Unshipped"), [Header, .. unshipped]);
    }

    private void AssertLists(string library, string[] shipped, string[] unshipped)
    {
        Assert.Equal([Header, .. shipped], File.ReadAllLines(ListPath(library, "Shipped")));
        Assert.Equal([Header, .. unshipped], File.ReadAllLines(ListPath(library, "Unshipped")));
    }

    private string ListPath(string library, string list)
    {
        return _checkout.PathTo("values", "src", library, $"PublicAPI.{list}.txt");
    }
}
