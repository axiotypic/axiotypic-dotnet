// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Plot;

namespace Axiotypic.Statistics.Bayesian.Plot;

public static partial class BayesPlots
{
    /// <summary>Overlays the observed density on the densities of whole simulated data sets.</summary>
    /// <param name="check">A predictive check with retained responses from equally weighted draws.</param>
    /// <param name="count">Maximum number of simulations, taking draws in turn from each chain.</param>
    /// <param name="options">Options passed to the kernel density estimator for every data set.</param>
    /// <remarks>
    /// Data sets of equal values have no curve unless you set <see cref="KernelDensityOptions.Bandwidth"/>. The description
    /// of the figure counts them.
    /// </remarks>
    /// <exception cref="ArgumentException">The draws carry importance weights, or the estimator refuses a data set, for
    /// example because a value lies outside the limits in the options.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The count is not positive, or an option is invalid.</exception>
    /// <exception cref="InvalidOperationException">The check kept only summary statistics.</exception>
    public static Figure Densities(PredictiveCheck check, int count = 50, KernelDensityOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(check);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(count);
        if (check.Source is UpdatedPosterior or ImportedPosterior { WeightCheck: not null })
        {
            throw new ArgumentException("Resample weighted draws before simulating equally weighted data sets.", nameof(check));
        }

        var simulations = check.Simulations;
        var response = simulations[check.Name];
        var observed = KernelDensity.Estimate<double>(check.Observed, options);
        var curves = new Curves();
        var constant = 0;
        var sample = new double[check.Observed.Length];
        for (var i = 0; i < count && i / simulations.Chains < simulations.Draws; i++)
        {
            var chain = response.ChainValues(i % simulations.Chains);
            var draw = i / simulations.Chains;
            for (var j = 0; j < sample.Length; j++)
            {
                sample[j] = chain[draw, j];
            }

            var curve = KernelDensity.Estimate<double>(sample, options);
            if (curve.Points.IsEmpty)
            {
                constant++;
                continue;
            }

            curves.Add(curve.Points.Span, curve.Heights.Span);
        }

        var values = Count(sample.Length, "observed value");
        var description = observed.Points.IsEmpty
            ? $"The {values} of {check.Name} are equal and have no curve. "
            : $"The thick curve estimates the density of {values} of {check.Name}. ";
        if (curves.Count > 0)
        {
            description += $"There {(curves.Count == 1 ? "is" : "are")} {Count(curves.Count, "thin curve")}, " +
                "one for each simulated data set of the same size.";
        }

        if (constant > 0)
        {
            description += $"{(curves.Count > 0 ? " Another " : "")}{Count(constant, "simulated data set")} had equal values and no curve.";
        }

        var panel = Panel.Create(
            curves.Line("simulated").WithColor(Teal).WithOpacity(0.3).WithLineWidth(1.2).WithTitle("Simulated"),
            Mark.Line(Column.Copy(observed.Points.Span), Column.Copy(observed.Heights.Span))
                .WithKey("observed").WithColor(Accent).WithLineWidth(3).WithTitle("Observed"))
            .WithX(Axis.Linear().WithTitle(check.Name))
            .WithY(Axis.Linear().WithTitle("Density"));
        return Figure.Single(panel)
            .WithTitle("Observed and simulated densities")
            .WithDescription(description);
    }

    /// <summary>Plots the empirical distribution of predictive probability integral transform (PIT) values.</summary>
    /// <param name="check">A predictive check with retained responses.</param>
    /// <param name="seed">Common seed for randomization within ties and the calibration check.</param>
    /// <remarks>Points mark the original PIT values of the observations that contribute most to the
    /// calibration test after its finite simulation correction. A posterior check can reuse the training data.</remarks>
    /// <exception cref="InvalidOperationException">The check kept only summary statistics.</exception>
    public static Figure Pit(PredictiveCheck check, ulong seed)
    {
        ArgumentNullException.ThrowIfNull(check);
        var values = check.Pit(seed).ToArray();
        var report = check.CheckCalibration(seed);
        return PitFigure(values, report, report.LeadingObservations.Select(item => values[item.Position]).ToArray());
    }

    /// <summary>Plots leave-one-out PIT values for continuous responses and marks the leading observations.</summary>
    /// <param name="values">Leave-one-out PIT values in observation order, with one value per unit.</param>
    /// <param name="draws">Number of predictions per observation across chains.</param>
    /// <param name="seed">Seed for the finite simulation correction.</param>
    /// <exception cref="ArgumentException">There are no values, or a unit has more than one.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The number of draws is not positive, or a value is outside
    /// 0 to 1.</exception>
    public static Figure Pit(IReadOnlyList<LooPitValue> values, int draws, ulong seed)
    {
        ArgumentNullException.ThrowIfNull(values);
        return LeaveOneOut(values, values.CheckCalibration(draws, seed));
    }

    /// <summary>Plots leave-one-out PIT values and marks the leading contributors to the calibration test.</summary>
    /// <param name="values">Leave-one-out PIT values in observation order, with one value per unit.</param>
    /// <param name="draws">Number of predictions per observation across chains.</param>
    /// <param name="uniforms">For counts, reuse the uniforms that randomized the PIT values.</param>
    /// <exception cref="ArgumentException">There are no values, a unit has more than one, or the number of uniforms
    /// differs from the number of values.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The number of draws is not positive, or a value or uniform is outside
    /// 0 to 1.</exception>
    public static Figure Pit(IReadOnlyList<LooPitValue> values, int draws, ReadOnlySpan<double> uniforms)
    {
        ArgumentNullException.ThrowIfNull(values);
        return LeaveOneOut(values, values.CheckCalibration(draws, uniforms));
    }

    private static Figure LeaveOneOut(IReadOnlyList<LooPitValue> values, CalibrationReport report)
    {
        // The report uses original unit identifiers, even for a subset in a different order.
        var byUnit = new Dictionary<int, double>(values.Count);
        foreach (var row in values)
        {
            if (!byUnit.TryAdd(row.Unit, row.Value))
            {
                throw new ArgumentException(FormattableString.Invariant($"Unit {row.Unit} has more than one PIT value."),
                    nameof(values));
            }
        }

        return PitFigure(values.Select(row => row.Value).ToArray(), report,
            report.LeadingObservations.Select(item => byUnit[item.Position]).ToArray());
    }

    private static Figure PitFigure(double[] values, CalibrationReport report, double[] marked)
    {
        var distribution = EmpiricalDistribution.Create<double>(values);
        var steps = new Curves();
        var x = 0.0;
        var y = 0.0;
        for (var i = 0; i < distribution.Points.Length; i++)
        {
            var nextX = distribution.Points[i];
            var nextY = distribution.Probabilities[i];
            steps.Add([x, nextX, nextX], [y, y, nextY]);
            x = nextX;
            y = nextY;
        }

        if (x < 1)
        {
            steps.Add([x, 1], [y, y]);
        }

        var unit = Column.Copy<double>([0, 1]);
        var panel = Panel.Create(
            Mark.Line(unit, unit).WithKey("uniform").WithColor(Ink).WithTitle("Uniform"),
            steps.Line("pit").WithColor(Teal).WithLineWidth(2).WithTitle("PIT"),
            Mark.Points(Column.Copy(marked), Column.Copy(marked.Select(distribution.CumulativeProbability).ToArray()))
                .WithKey("leading").WithColor(Accent).WithTitle("Leading observations"));
        var warnings = report.IsLeaveOneOut
            ? $" The check flagged {Count(report.ParetoWarnings.Count, "Pareto k warning")}."
            : "";
        return UnitSquare(panel, "PIT value", "Cumulative fraction")
            .WithTitle(report.IsLeaveOneOut ? "Leave-one-out PIT values" : "Predictive PIT values")
            .WithDescription(
                $"The steps show the cumulative fraction of {Count(values.Length, "PIT value")} against the uniform diagonal. " +
                "Points mark the original values of the observations that contribute most to the calibration test, " +
                $"{marked.Length} in all.{warnings}");
    }
}
