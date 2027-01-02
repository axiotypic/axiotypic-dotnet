// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Axiotypic.Content;

namespace Axiotypic.Statistics.Bayesian;

public sealed class PredictiveContentTests
{
    private static readonly ScoringTarget s_target = new("y", LikelihoodKind.Density, [0, 1, 2], null, null);

    [Fact]
    public void ScoreTotalsAndWarningCountsSurviveARowLimit()
    {
        var score = new PredictiveScore(s_target, PredictiveCriterion.PsisLoo,
            [new(0, -1, 0.5, 0.9, true), new(1, -2, 0.75, double.PositiveInfinity, true), new(2, -3, 0.5, 0.3, false)],
            [-0.5, -1.25, -2.5]);
        var blocks = score.ToContent(new() { MaxRows = 1 }).Blocks;
        var summary = Assert.IsType<TableBlock>(blocks[0]);
        Assert.Equal(["Criterion", "ELPD", "SE", "Effective parameters", "Units", "Exact refits", "Warnings"],
            summary.Columns.Select(column => column.Text.ToString()));
        Assert.Equal(["PSIS-LOO", "-6.00000", "1.73205", "1.75000", "3", "0", "2"],
            Assert.Single(summary.Rows).Select(cell => cell.ToString()));
        var warning = Assert.IsType<CalloutBlock>(blocks[1]);
        Assert.Equal(CalloutKind.Warning, warning.Kind);
        Assert.Contains("2 of 3 units", warning.Text.ToString(), StringComparison.Ordinal);
        Assert.Contains("Pareto k", warning.Text.ToString(), StringComparison.Ordinal);
        var units = Assert.IsType<TableBlock>(blocks[2]);
        Assert.Equal(new OmittedRows(1, 1), units.OmittedRows);
        Assert.Equal(["0", "-1.00000"], Assert.Single(units.Rows).Select(cell => cell.ToString()));
        var updated = score.WithExactRefits(new Dictionary<int, double> { [0] = -1.25 });
        var content = updated.ToContent(ContentOptions.Default);
        var row = Assert.Single(Assert.IsType<TableBlock>(content.Blocks[0]).Rows);
        Assert.Equal(["1", "1"], row.Skip(5).Select(cell => cell.ToString()));
        Assert.Equal("1", Assert.Single(Assert.IsType<TableBlock>(content.Blocks[2]).Rows)[0].ToString());
        Assert.Contains("-6,25000", TextContentWriter.Render(updated, new() { FormatProvider = CultureInfo.GetCultureInfo("de-DE") }),
            StringComparison.Ordinal);
        Assert.Contains("-6.25000", updated.ToString(), StringComparison.Ordinal);
        Assert.Throws<ArgumentNullException>("options", () => score.ToContent(null!));
    }

    [Fact]
    public void TheDifferenceIsPairedAndTheWarningFollowsEitherScore()
    {
        var reference = new PredictiveScore(s_target, PredictiveCriterion.Waic,
            [new(0, -3, 0.1, null, false), new(1, -4, 0.1, null, false), new(2, -5, 0.2, null, false)], null);
        var candidate = new PredictiveScore(s_target, PredictiveCriterion.Waic,
            [new(0, -2, 0.7, null, true), new(1, -4, 0.1, null, false), new(2, -3, 0.3, null, false)], null);
        Assert.Single(reference.ToContent(ContentOptions.Default).Blocks);
        Assert.Contains("log likelihood", candidate.ToString(), StringComparison.Ordinal);
        var comparison = ModelComparison.Compare(reference, candidate);
        var blocks = comparison.ToContent(ContentOptions.Default).Blocks;
        var table = Assert.IsType<TableBlock>(blocks[0]);
        Assert.Equal(["Criterion", "Difference", "Paired SE"], table.Columns.Select(column => column.Text.ToString()));
        Assert.Equal(["WAIC", "3.00000", "1.73205"], Assert.Single(table.Rows).Select(cell => cell.ToString()));
        Assert.Contains("candidate minus reference", comparison.ToString(), StringComparison.Ordinal);
        Assert.Contains("positive difference favors the candidate", comparison.ToString(), StringComparison.Ordinal);
        Assert.Equal(CalloutKind.Warning, Assert.IsType<CalloutBlock>(blocks[1]).Kind);
        Assert.Contains("Warning:", ModelComparison.Compare(candidate, reference).ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("Warning:", ModelComparison.Compare(reference, reference).ToString(), StringComparison.Ordinal);
        Assert.Throws<ArgumentNullException>("options", () => comparison.ToContent(null!));
    }

    [Fact]
    public void OneUnitHasNoStandardErrorAndATinyDifferenceRemainsVisible()
    {
        PredictiveScore One(double elpd) => new(s_target with { Data = [1] }, PredictiveCriterion.Waic,
            [new(0, elpd, 0, null, false)], null);
        var score = One(0);
        var comparison = ModelComparison.Compare(score, One(1e-9));
        Assert.Contains("no standard error", score.ToString(), StringComparison.Ordinal);
        Assert.Contains("no paired standard error", comparison.ToString(), StringComparison.Ordinal);
        Assert.Contains("1E-09", comparison.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void TheFourChecksAndEveryFailedWeightWarningPrecedeTheSensitivities()
    {
        const string Name = "x|y\n\u202Ez";
        var token = TestContext.Current.CancellationToken;
        var model = new Model();
        var x = model.Parameter(Name, new Normal(0, 1));
        model.Deterministic("twice", 2 * x);
        model.Observe("y", new Normal(x, 1), [1.0]);
        // Fewer than five draws in each tail makes the Pareto fit impossible.
        var fit = model.Sample(new NutsOptions(435) { Chains = 1, Warmup = 100, Draws = 12 }, cancellationToken: token);
        var result = model.Sensitivity(fit, cancellationToken: token);
        var blocks = result.ToContent(new() { MaxRows = 1 }).Blocks;
        var weights = Assert.IsType<TableBlock>(blocks[0]);
        string[] labels = ["Prior", "Prior", "Likelihood", "Likelihood"];
        string[] powers = ["0.99", "1.01", "0.99", "1.01"];
        UpdatedPosterior[] changes = [result.WeakerPrior, result.StrongerPrior, result.WeakerLikelihood, result.StrongerLikelihood];
        for (var i = 0; i < changes.Length; i++)
        {
            var check = changes[i].UpdateDiagnostics.WeightCheck;
            Assert.False(check.Passed);
            Assert.Equal([labels[i], powers[i], "Infinity", check.Threshold.ToString("G6", CultureInfo.InvariantCulture), "Failed"],
                weights.Rows[i].Select(cell => cell.ToString()));
            var warning = Assert.IsType<CalloutBlock>(blocks[i + 1]);
            Assert.Equal(CalloutKind.Warning, warning.Kind);
            Assert.StartsWith($"{labels[i]} at power {powers[i]} failed", warning.Text.ToString(), StringComparison.Ordinal);
        }

        var table = Assert.IsType<TableBlock>(blocks[5]);
        Assert.Equal(new OmittedRows(1, 1), table.OmittedRows);
        Assert.Equal(Name, Assert.Single(table.Rows)[0].ToString());
        var all = Assert.IsType<TableBlock>(result.ToContent(new() { MaxRows = null, MaxDigits = null }).Blocks[^1]);
        Assert.Equal(result.Quantities.Count, all.Rows.Length);
        for (var i = 0; i < all.Rows.Length; i++)
        {
            Assert.Equal(result.Quantities[i].Name, all.Rows[i][0].ToString());
            Assert.Equal(result.Quantities[i].Prior, double.Parse(all.Rows[i][1].ToString(), CultureInfo.InvariantCulture));
            Assert.Equal(result.Quantities[i].Likelihood, double.Parse(all.Rows[i][2].ToString(), CultureInfo.InvariantCulture));
        }

        Assert.Contains(@"x|y\n\u202Ez", result.ToString(), StringComparison.Ordinal);
        Assert.Contains(@"x\|y\\n\\u202Ez", MarkdownContentWriter.Render(result), StringComparison.Ordinal);
        Assert.Contains(@"x|y\n\u202Ez", HtmlContentWriter.Render(result), StringComparison.Ordinal);
        Assert.Throws<ArgumentNullException>("options", () => result.ToContent(null!));
    }
}
