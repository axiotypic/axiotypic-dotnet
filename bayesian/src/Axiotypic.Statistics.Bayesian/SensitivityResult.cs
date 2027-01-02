// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Content;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>Changes in the posterior after four small adjustments to the prior or the likelihood.</summary>
/// <remarks>
/// Each adjustment reuses the same draws. Raising a density to the power 1.01 makes high-density values
/// slightly more prominent relative to low-density values. A power of 0.99 does the reverse. The resulting
/// changes describe sensitivity near the chosen model. Larger changes in the assumptions can behave differently.
/// Check <see cref="UpdateDiagnostics.WeightCheck"/> on each result before interpreting the sensitivities.
/// A failed check means that the original draws may not cover the changed posterior well enough.
/// See <see href="https://doi.org/10.1007/s11222-023-10366-5">Kallioinen et al. (2024)</see>, sections 2.3 and 2.4.
/// </remarks>
public sealed class SensitivityResult : IContentSource
{
    private const double Lower = 0.99;
    private const double Upper = 1.01;

    internal SensitivityResult(Posterior source, string[] names, double[] prior, double[] likelihood, CancellationToken token)
    {
        PriorNames = Array.AsReadOnly(names);
        WeakerPrior = Scale(prior, Lower);
        StrongerPrior = Scale(prior, Upper);
        WeakerLikelihood = Scale(likelihood, Lower);
        StrongerLikelihood = Scale(likelihood, Upper);

        var results = new List<ElementSensitivity>();
        var order = new int[prior.Length];
        foreach (var variable in source.Variables)
        {
            for (var element = 0; element < variable.Length; element++)
            {
                token.ThrowIfCancellationRequested();
                var values = variable.Draws(element);
                for (var i = 0; i < order.Length; i++)
                {
                    order[i] = i;
                }

                Array.Sort(values, order);
                results.Add(new ElementSensitivity(variable, element,
                    Measure(values, order, WeakerPrior, StrongerPrior),
                    Measure(values, order, WeakerLikelihood, StrongerLikelihood)));
            }
        }

        Quantities = results.AsReadOnly();

        UpdatedPosterior Scale(double[] logDensity, double power) =>
            source.Reweight(draw => (power - 1) * logDensity[draw.Chain * source.Draws + draw.Draw],
                cancellationToken: token);
    }

    /// <summary>Gets the names of the jointly scaled prior factors in declaration order.</summary>
    public IReadOnlyList<string> PriorNames { get; }

    /// <summary>Gets one result per retained element, in posterior variable and element order.</summary>
    public IReadOnlyList<ElementSensitivity> Quantities { get; }

    /// <summary>Gets the draws with the selected prior raised to 0.99, including the weight check.</summary>
    public UpdatedPosterior WeakerPrior { get; }

    /// <summary>Gets the draws with the selected prior raised to 1.01, including the weight check.</summary>
    public UpdatedPosterior StrongerPrior { get; }

    /// <summary>Gets the draws with the likelihood raised to 0.99, including the weight check.</summary>
    public UpdatedPosterior WeakerLikelihood { get; }

    /// <summary>Gets the draws with the likelihood raised to 1.01, including the weight check.</summary>
    public UpdatedPosterior StrongerLikelihood { get; }

    /// <summary>Describes the four weight checks before the sensitivities of individual quantities.</summary>
    /// <param name="options">The culture and precision for numbers and the maximum number of quantities to show.</param>
    /// <returns>All four checks, a warning for each failure, then a table of sensitivities in posterior order.</returns>
    public RichContent ToContent(ContentOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        (string Factor, double Power, WeightCheck Check)[] checks =
        [
            ("Prior", Lower, WeakerPrior.UpdateDiagnostics.WeightCheck),
            ("Prior", Upper, StrongerPrior.UpdateDiagnostics.WeightCheck),
            ("Likelihood", Lower, WeakerLikelihood.UpdateDiagnostics.WeightCheck),
            ("Likelihood", Upper, StrongerLikelihood.UpdateDiagnostics.WeightCheck),
        ];
        var weights = TableBlock.Create(options, checks,
            new("Factor", row => row.Factor),
            new("Power", row => row.Power) { Format = "F2" },
            new("Pareto k", row => row.Check.HasTiedMaximum ? "Tied maximum" : options.Text($"{row.Check.ParetoK:G6}"))
            {
                Alignment = CellAlignment.End,
            },
            new("Limit", row => row.Check.Threshold) { Format = "G6" },
            new("Weight check", row => row.Check.Passed ? "Passed" : "Failed"));
        var warnings = checks.Where(row => !row.Check.Passed).Select(row => new CalloutBlock(CalloutKind.Warning,
            options.Text($"{row.Factor} at power {row.Power:F2} failed the weight check. Refit before interpreting the sensitivities.")));
        var shown = Math.Min(Quantities.Count, options.MaxRows ?? int.MaxValue);
        var sensitivities = new TableBlock(TableBlock.Create(options, Quantities.Take(shown),
            new("name", row => row.Name), new("prior", row => row.Prior), new("likelihood", row => row.Likelihood)))
        {
            Title = "Sensitivity to the prior and likelihood",
            OmittedRows = shown < Quantities.Count ? new(shown, Quantities.Count - shown) : null,
        };
        return RichContent.Create([weights, .. warnings, sensitivities]);
    }

    /// <summary>Writes the content from <see cref="ToContent"/> as plain text in the invariant culture.</summary>
    /// <returns>The text. Each line ends with <c>\n</c>.</returns>
    public override string ToString() => TextContentWriter.Render(this);

    // Kallioinen et al. (2024), https://doi.org/10.1007/s11222-023-10366-5.
    // Like ArviZ psense, take the larger distance for x and -x at each power before averaging the slopes.
    private static double Measure(double[] values, int[] order, UpdatedPosterior lower, UpdatedPosterior upper)
    {
        if (values[0] == values[^1])
        {
            return 0;
        }

        return 0.5 * (Distance(lower) / -Math.Log2(Lower) + Distance(upper) / Math.Log2(Upper));

        double Distance(UpdatedPosterior fit)
        {
            if (double.IsNegativeInfinity(fit.UpdateDiagnostics.WeightCheck.ParetoK))
            {
                return 0;
            }

            var weights = fit.Importance!.Normalized;
            return Math.Max(CumulativeDistance(values, order, weights, 1), CumulativeDistance(values, order, weights, -1));
        }
    }

    private static double CumulativeDistance(double[] values, int[] order, double[] weights, int step)
    {
        // Rescaling the integration axis cancels in the ratio and keeps even opposite extremes in range.
        var magnitude = Math.Max(Math.Abs(values[0]), Math.Abs(values[^1]));
        var scale = Math.ScaleB(1, Math.Min(1023, -Math.ILogB(magnitude)));
        var mass = new CompensatedSum();
        var divergence = new CompensatedSum();
        var bound = new CompensatedSum();
        var i = step > 0 ? 0 : values.Length - 1;
        for (var count = 1; count < values.Length; count++, i += step)
        {
            mass.Add(weights[order[i]]);
            if (values[i] == values[i + step])
            {
                continue;
            }

            var width = Math.Abs(values[i + step] * scale - values[i] * scale);
            var p = (double)count / values.Length;
            var q = mass.Value;
            var area = width * (p + q);
            bound.Add(area);
            divergence.Add(area * JensenShannon(Math.Abs(p - q) / (p + q)));
        }

        return Math.Sqrt(divergence.Value / (bound.Value * Math.Log(2)));
    }

    // Combine the two directed divergences before integrating. For close CDFs the linear terms cancel,
    // leaving r²/2 + r⁴/12 + r⁶/30 + ... where r = |p - q| / (p + q).
    private static double JensenShannon(double r)
    {
        if (r < 0.001)
        {
            var square = r * r;
            return square * (0.5 + square * (1.0 / 12 + square / 30));
        }

        return r == 1 ? Math.Log(2)
            : 0.5 * ((1 + r) * Math.Log(1 + r) + (1 - r) * Math.Log(1 - r));
    }
}
