// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Plot;
using Axiotypic.Statistics.Bayesian;
using Axiotypic.Statistics.Bayesian.Plot;

/// <summary>
/// Traces an expected response in the fixed record of the ChainPredictions sample. It has two chains of eight draws, one
/// divergence, and neither energies nor termination reasons.
/// </summary>
internal static class TraceCheck
{
    // The recorded levels of the first chain. The second chain adds ten to each.
    private static readonly int[] Levels = [0, 2, 1, 4, 3, 6, 5, 7];

    internal static void Run()
    {
        using var record = typeof(TraceCheck).Assembly.GetManifestResourceStream("shifted.json")!;
        var fit = ImportedPosterior.FromNetMC(record, PhiloxStreams.Scheme);
        var batch = fit.BeginUpdate();
        batch.Outcome("next", new Normal((2 * batch.Fitted("level")) + 1, 1), 1);
        var next = batch.PredictExpectedResponse(fit).Quantities.Single();
        var trace = fit.Trace(next);

        CheckRows(trace);
        CheckDiagnostics(trace);
        CheckFigure(trace, BayesPlots.Trace(trace), "The checks raised 7 warnings.");

        // Looser limits remove the findings. The checks without records still cannot pass, and the figure still marks the
        // divergence.
        var loose = fit.Trace(next, new SamplingCheckOptions(maxRHat: 100, minEssPerChain: 0, maxDivergencesPerChain: 1));
        Require(loose.Check.Findings.Count == 0 && !loose.Check.Passed, "looser limits must leave only the missing records");
        CheckFigure(loose, BayesPlots.Trace(loose));
        Console.WriteLine("Passed the trace");
    }

    private static void CheckRows(SamplingTrace trace)
    {
        var rows = trace.Rows.ToArray();
        Require(rows.Length == 16, "the trace must have 16 rows");
        foreach (var (index, row) in rows.Index())
        {
            var (chain, draw) = (index / 8, index % 8);
            var response = (2 * (Levels[draw] + (10 * chain))) + 1;
            Require((row.Chain, row.Draw, row.Value) == (chain, draw, response), $"row {index} has the wrong value");
            Require(row.Diverged == ((chain, draw) == (1, 3)), $"row {index} has the wrong divergence");
            Require(row.Energy is null && row.Termination is null, $"row {index} has a record that the file lacks");
        }
    }

    // One divergence, then the rank R-hat and both effective sample sizes of the level and of the response.
    private static void CheckDiagnostics(SamplingTrace trace)
    {
        SamplingDiagnostic[] each = [SamplingDiagnostic.RankNormalizedRHat, SamplingDiagnostic.BulkEffectiveSampleSize,
            SamplingDiagnostic.TailEffectiveSampleSize];
        var expected = each.Concat(each).Append(SamplingDiagnostic.Divergences).Order();
        Require(trace.Check.Findings.Select(finding => finding.Diagnostic).Order().SequenceEqual(expected),
            "the findings differ from those of the sample");
        Require(trace.Check.Unavailable.Select(missing => missing.Diagnostic).Order().SequenceEqual(
            [SamplingDiagnostic.MaximumDepthHits, SamplingDiagnostic.Ebfmi]),
            "the depth limit and the energies must be unavailable");
    }

    private static void CheckFigure(SamplingTrace trace, Figure figure, params string[] warnings)
    {
        Require((figure.Rows, figure.Columns) == (2, 1), "the figure must have one panel for each chain");
        for (var chain = 0; chain < 2; chain++)
        {
            var rows = trace.Rows.Where(row => row.Chain == chain).ToArray();
            Data.MustEqual(figure.Panels[chain], "trace", Mark.Line(
                Column.Copy(rows.Select(row => row.Draw).ToArray()), Column.Copy(rows.Select(row => row.Value).ToArray())));
        }

        Require(figure.Panels[0].Layers.Length == 1, "the first chain has no divergence to mark");
        Data.MustEqual(figure.Panels[1], "divergences", Mark.Points(Column.Copy([3]), Column.Copy([29d])));

        var svg = Svg.Write(figure, 800, 560);
        svg.MustSay("Expected response by chain",
        [
            "Each panel shows next[0] for 8 retained draws.", "Chain 0 had 0 divergences.",
            "Chain 1 diverged at draw 3, where next[0] was 29. Sampling checks did not pass.",
            .. trace.Check.Unavailable.Select(missing => missing.ToString()), .. warnings,
            "depth limit hits unavailable", "E-BFMI unavailable", "Retained draw", "Divergence",
        ]);
        svg.MustEqual(Svg.Write(figure, 800, 560));
        Require(svg.Description.Contains("warning", StringComparison.Ordinal) == (warnings.Length > 0),
            "the description must count warnings only when the checks raised them");
    }

    private static void Require(bool condition, string problem)
    {
        if (!condition)
        {
            throw new InvalidOperationException($"trace: {problem}.");
        }
    }
}
