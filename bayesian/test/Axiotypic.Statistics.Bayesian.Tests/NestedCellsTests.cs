// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;
using Axiotypic.Statistics.Modeling;
using static Axiotypic.Statistics.Bayesian.SavedPosteriorFiles;

namespace Axiotypic.Statistics.Bayesian;

// The cells of a table are named after the keys of its groups. If those cells became the categories, rows or columns of
// another table, a saved file would hold their names and not their keys.
public sealed class NestedCellsTests
{
    private static readonly string[] Outer = ["categories", "rows", "columns"];
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public static TheoryData<string, string, bool> Nested()
    {
        var data = new TheoryData<string, string, bool>();
        foreach (var inner in new[] { "shares", "shares of named categories", "table", "table with keys for rows", "table with keys for columns" })
        {
            foreach (var outer in Outer)
            {
                data.Add(inner, outer, false);
                data.Add(inner, outer, true);
            }
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(Nested))]
    public void ATableRefusesCellsNamedAfterKeys(string inner, string outer, bool reloaded)
    {
        var cells = Cells(inner, reloaded);
        var model = new Model();
        var error = Assert.Throws<ArgumentException>(() => Declare(model, outer, cells));
        Assert.Equal(outer == "categories" ? "dimension" : outer, error.ParamName);
        Assert.Contains("'child, mode'", error.Message, StringComparison.Ordinal);

        // The refusal leaves the name free, and the names alone are allowed.
        Declare(model, outer, new Dimension(cells.Name, cells.ElementNames!));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CellsOfATableWithoutKeysAreOnlyNames(bool reloaded)
    {
        var cells = Cells("table of names", reloaded);
        Assert.All(Outer, outer => Declare(new Model(), outer, cells));
    }

    // Other values take only the names of the cells, so their dimension has no keys to lose.
    [Theory]
    [InlineData("shares")]
    [InlineData("shares of named categories")]
    [InlineData("table")]
    public void CellsReusedForOtherValuesAreOnlyNames(string inner)
    {
        var model = new Model();
        model.Parameter("q", new Normal(0, 1), Cells(inner, false));
        var draws = model.SamplePrior(5, 1, Token);
        Assert.All(Outer, outer => Declare(new Model(), outer, draws["q"].Dimension!));
        Assert.All(Outer, outer => Declare(new Model(), outer, Load<PriorDraws>(Save(draws))["q"].Dimension!));
    }

    private static Dimension Cells(string inner, bool reloaded)
    {
        var children = GroupIndex.Create(Series.Create([7, 8], name: "child"), [7, 8]);
        var modes = GroupIndex.Create(Series.Create([1, 2], name: "mode"), [1, 2]);
        var (childNames, modeNames) = (new Dimension("child", ["7", "8"]), new Dimension("mode", ["1", "2"]));
        var model = new Model();
        switch (inner)
        {
            case "shares":
                model.ProportionsBy("p", new Dirichlet(1, 1), children, Dimension.ForGroups(modes));
                break;
            case "shares of named categories":
                model.ProportionsBy("p", new Dirichlet(1, 1), children, modeNames);
                break;
            default:
                model.ZeroSumTable("p", 1, inner is "table" or "table with keys for rows" ? Dimension.ForGroups(children) : childNames,
                    inner is "table" or "table with keys for columns" ? Dimension.ForGroups(modes) : modeNames);
                break;
        }

        var draws = model.SamplePrior(5, 1, Token);
        return (reloaded ? Load<PriorDraws>(Save(draws)) : draws)["p"].Dimension!;
    }

    private static void Declare(Model model, string outer, Dimension cells)
    {
        var years = GroupIndex.Create(Series.Create([2024, 2025], name: "year"), [2024, 2025]);
        if (outer == "categories")
        {
            model.ProportionsBy("next", new Dirichlet(1, 1, 1, 1), years, cells);
            return;
        }

        var side = Dimension.ForGroups(years);
        model.ZeroSumTable("next", 1, outer == "rows" ? cells : side, outer == "rows" ? side : cells);
    }
}
