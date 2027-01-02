// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Plot;

namespace Axiotypic.Statistics.Bayesian.Plot;

public static partial class BayesPlots
{
    /// <summary>
    /// Overlays the distribution of the observed measurements on distributions from replicated data sets.
    /// </summary>
    /// <param name="check">
    /// A predictive check with retained simulations from equally weighted draws. For weighted draws, resample before
    /// generating the simulations.
    /// </param>
    /// <param name="count">
    /// Maximum number of simulated data sets to examine (default 50). Take the first draw from each chain, then the second from
    /// each, until reaching this limit or exhausting the draws.
    /// </param>
    /// <param name="options">
    /// Options for each kernel density estimate. By default the estimator chooses the bandwidth separately for each
    /// data set.
    /// </param>
    /// <returns>
    /// A thick curve for the observations and a thin curve for each simulation where the density can be estimated.
    /// </returns>
    /// <remarks>
    /// <para>
    /// Each simulation is a complete set of responses from one joint draw. Compare the locations, widths and tails of
    /// the curves. For example, if nearly all simulated curves are narrower than the observed curve, the model may
    /// understate the variation in individual readings. Overlaying simulations shows how much the shape can vary
    /// between data sets of the observed size. Pooling all simulated readings into one curve would hide that variation.
    /// </para>
    /// <para>
    /// A kernel density estimate smooths the sample by averaging bell curves centered on its values. The bandwidth
    /// controls their width. Area over a range estimates its probability. The height is a density and can exceed one.
    /// A shared bandwidth makes it easier to compare shapes at the same degree of smoothing.
    /// </para>
    /// <para>
    /// Automatic bandwidth selection gives no curve for a single value or a constant sample. The description reports
    /// omitted curves. Set a positive <see cref="KernelDensityOptions.Bandwidth"/> in measurement units to include
    /// them. An omitted simulation still counts toward <paramref name="count"/>.
    /// </para>
    /// </remarks>
    /// <example>
    /// Compare the same replications two ways. The density plot shows the spread across readings. The probability
    /// integral transform (PIT) plot locates each reading in its own predictive distribution. Only the density
    /// plot is limited to 20 simulated data sets. The PIT calculation uses all retained simulations.
    /// <code language="csharp">
    /// using Axiotypic.Statistics;
    /// using Axiotypic.Statistics.Bayesian;
    /// using Axiotypic.Statistics.Bayesian.Plot;
    ///
    /// var model = new Model();
    /// var mu = model.Parameter("mu", new Normal(0, 2));
    /// model.Observe("reading", new Normal(mu, 1), [0.2, -1.1, 0.7, 1.5, -0.4, 0.1]);
    /// var fit = model.Sample(new NutsOptions(42));
    /// var check = model.CheckPredictions(fit, "reading", seed: 43);
    /// var smoothing = new KernelDensityOptions { Bandwidth = 0.4 };
    /// var densities = BayesPlots.Densities(check, count: 20, options: smoothing);
    /// var percentiles = BayesPlots.Pit(check, seed: 44);
    /// </code>
    /// <code language="fsharp">
    /// open System
    /// open Axiotypic.Statistics
    /// open Axiotypic.Statistics.Bayesian
    /// open Axiotypic.Statistics.Bayesian.Plot
    ///
    /// let model = Model()
    /// let mu = model.Parameter("mu", Normal(0., 2.))
    /// let y = [| 0.2; -1.1; 0.7; 1.5; -0.4; 0.1 |]
    /// model.Observe("reading", Normal(mu, 1.), ReadOnlySpan y)
    /// let fit = model.Sample(NutsOptions(42UL))
    /// let check = model.CheckPredictions(fit, "reading", 43UL)
    /// let smoothing = KernelDensityOptions(Bandwidth = Nullable 0.4)
    /// let densities = BayesPlots.Densities(check, count = 20, options = smoothing)
    /// let percentiles = BayesPlots.Pit(check, 44UL)
    /// </code>
    /// </example>
    /// <exception cref="ArgumentNullException"><paramref name="check"/> is null.</exception>
    /// <exception cref="ArgumentException">
    /// The check uses importance weights or a data set is incompatible with the estimator, for example because a value
    /// lies outside the specified limits.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// The count is not positive or a density option is invalid.
    /// </exception>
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

        // Dashes on many thin curves that overlap would be hard to read, so the one thick curve has them.
        var panel = Panel.Create(
            curves.Line("simulated").WithColor(Teal).WithOpacity(0.3).WithLineWidth(1.2).WithDashes(LineDashes.Solid).WithTitle("Simulated"),
            Mark.Line(Column.Copy(observed.Points.Span), Column.Copy(observed.Heights.Span))
                .WithKey("observed").WithColor(Accent).WithLineWidth(3).WithDashes(LineDashes.Dashed).WithTitle("Observed"))
            .WithX(Axis.Linear().WithTitle(check.Name))
            .WithY(Axis.Linear().WithTitle("Density"));
        return Figure.Single(panel)
            .WithTitle("Observed and simulated densities")
            .WithDescription(description);
    }

    /// <summary>
    /// Shows where the observations fall in their predictive distributions using the probability integral transform
    /// (PIT).
    /// </summary>
    /// <param name="check">
    /// A predictive check with retained simulated responses. Each observation is compared with its own replications.
    /// </param>
    /// <param name="seed">
    /// Seed for breaking ties in counts and for correcting the calibration test for a finite number of draws. The
    /// simulations in the check stay fixed.
    /// </param>
    /// <returns>
    /// A step curve showing the fraction of PIT values at or below each horizontal position, with a diagonal for a
    /// uniform distribution.
    /// </returns>
    /// <remarks>
    /// <para>
    /// For a continuous response the PIT is the share of predictions at or below the observation. A value of 0.9 means
    /// that 90% of the predicted values were no higher. For counts, take the share strictly below plus a random
    /// fraction of the ties. Both calculations use the simulation weights. The figure leaves out counts from rows
    /// without trials, which can only be 0.
    /// </para>
    /// <para>
    /// At a horizontal position of 0.2 the diagonal has height 0.2. A curve above it there means more than 20% of the
    /// observations fell in the bottom fifth of their predictive distributions. Posterior checks can reuse the training
    /// data, pulling PIT values toward the middle. Use leave-one-out PIT values to assess held-out predictions.
    /// </para>
    /// <para>
    /// <see cref="PredictiveCheck.CheckCalibration"/> adjusts for the finite number of draws before testing uniformity.
    /// The plot marks the original PIT values for up to three observations with the largest positive contributions.
    /// The points can overlap or be absent. Call <c>check.CheckCalibration(seed)</c> with the same seed and inspect
    /// <see cref="CalibrationReport.LeadingObservations"/> to identify those observations. See <see cref="Densities"/>
    /// for a worked example.
    /// </para>
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="check"/> is null.</exception>
    /// <exception cref="InvalidOperationException">
    /// A measurement is missing, no simulations were kept or no observation has trials.
    /// </exception>
    public static Figure Pit(PredictiveCheck check, ulong seed)
    {
        ArgumentNullException.ThrowIfNull(check);
        var values = check.Pit(seed);
        var report = check.CheckCalibration(seed);
        var omitted = report.OmittedPositions.ToHashSet();
        return PitFigure(values.Where((_, i) => !omitted.Contains(i)).ToArray(), report,
            report.LeadingObservations.Select(item => values[item.Position]).ToArray());
    }

    /// <summary>Plots leave-one-out probability integral transform (PIT) values for continuous responses.</summary>
    /// <param name="values">
    /// One value per observation from <see cref="PointwiseLogLikelihood.LooPit"/>. Each unit identifier must be unique.
    /// A reordered subset is allowed.
    /// </param>
    /// <param name="draws">
    /// Total number of predictions per observation across all chains, for example <c>fit.Chains * fit.Draws</c>.
    /// </param>
    /// <param name="seed">
    /// Seed for the independent uniform draws used to correct the calibration test for a finite number of predictions.
    /// </param>
    /// <returns>
    /// A cumulative step curve of the original PIT values against the uniform diagonal. Points identify the leading
    /// contributions to the calibration test. The description counts Pareto k warnings.
    /// </returns>
    /// <remarks>
    /// <para>
    /// Each value estimates the probability of a response no higher than the observed one when that observation is left
    /// out. Well-calibrated continuous predictions should give roughly uniform values, so the step curve should follow
    /// the diagonal, with some random variation. The calculation reweights draws from the full fit to approximate
    /// leaving out each observation. A high Pareto k warns that a few draws may have too much influence for that
    /// approximation to be reliable. Check <see cref="CalibrationReport.ParetoWarnings"/> separately from the plotted
    /// points, which identify contributions to the calibration test.
    /// </para>
    /// <para>
    /// Use noisy simulated responses in the same chain, draw and observation order as the likelihoods. The seed
    /// affects the test and which observations it highlights. The step curve uses the original PIT values. For counts
    /// use the overload that accepts the uniforms used to break ties.
    /// </para>
    /// </remarks>
    /// <example>
    /// Compare each reading with predictions made as if it had been left out. The tensor holds one simulated value
    /// for each combination of chain, draw and reading. Inspect <c>report.LeadingObservations</c> to identify the
    /// marked readings and <c>report.ParetoWarnings</c> to check the approximation.
    /// <code language="csharp">
    /// using System.Numerics.Tensors;
    /// using Axiotypic.Statistics.Bayesian;
    /// using Axiotypic.Statistics.Bayesian.Plot;
    ///
    /// double[] y = [0.8, 1.2, 0.5, 1.5, 0.6, 1.4];
    /// var model = new Model();
    /// var mu = model.Parameter("mu", new Normal(0, 2));
    /// model.Observe("y", new Normal(mu, 1), y);
    /// var fit = model.Sample(new NutsOptions(42));
    /// var draws = fit.Chains * fit.Draws;
    /// var samples = new TensorSpan&lt;double&gt;(new double[draws * y.Length], [fit.Chains, fit.Draws, y.Length]);
    /// model.Simulate(fit, 43)["y"].CopyDrawsTo(samples);
    /// var values = model.LogLikelihood(fit, "y").LooPit(samples);
    /// var report = values.CheckCalibration(draws, seed: 44);
    /// var figure = BayesPlots.Pit(values, draws, seed: 44);
    /// </code>
    /// <code language="fsharp">
    /// open System
    /// open System.Numerics.Tensors
    /// open Axiotypic.Statistics.Bayesian
    /// open Axiotypic.Statistics.Bayesian.Plot
    ///
    /// let y = [| 0.8; 1.2; 0.5; 1.5; 0.6; 1.4 |]
    /// let model = Model()
    /// let mu = model.Parameter("mu", Normal(0., 2.))
    /// model.Observe("y", Normal(mu, 1.), ReadOnlySpan y)
    /// let fit = model.Sample(NutsOptions(42UL))
    /// let draws = fit.Chains * fit.Draws
    ///
    /// let looValues () =
    ///     let shape = ReadOnlySpan [| nativeint fit.Chains; nativeint fit.Draws; nativeint y.Length |]
    ///     let buffer = Array.zeroCreate&lt;float&gt; (draws * y.Length)
    ///     let samples = TensorSpan&lt;float&gt;(buffer, shape)
    ///     let simulated = model.Simulate(fit, 43UL)
    ///     simulated["y"].CopyDrawsTo(samples)
    ///     model.LogLikelihood(fit, "y").LooPit(ReadOnlyTensorSpan&lt;float&gt;(buffer, shape))
    ///
    /// let values = looValues ()
    /// let report = values.CheckCalibration(draws, 44UL)
    /// let figure = BayesPlots.Pit(values, draws, 44UL)
    /// </code>
    /// </example>
    /// <exception cref="ArgumentNullException"><paramref name="values"/> is null.</exception>
    /// <exception cref="ArgumentException">There are no values with trials or a unit identifier occurs more than once.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// The draw count is not positive or a PIT value is outside [0, 1].
    /// </exception>
    public static Figure Pit(IReadOnlyList<LooPitValue> values, int draws, ulong seed)
    {
        ArgumentNullException.ThrowIfNull(values);
        return LeaveOneOut(values, values.CheckCalibration(draws, seed));
    }

    /// <summary>
    /// Plots leave-one-out probability integral transform (PIT) values with a supplied random number for each
    /// observation.
    /// </summary>
    /// <param name="values">
    /// One value per observation from <see cref="PointwiseLogLikelihood.LooPit"/>. Each unit identifier must be unique.
    /// A reordered subset is allowed.
    /// </param>
    /// <param name="draws">
    /// Total number of predictions per observation across all chains, for example <c>fit.Chains * fit.Draws</c>.
    /// </param>
    /// <param name="uniforms">
    /// One independent uniform draw in [0, 1] per value, in the same order. For counts reuse the exact numbers passed
    /// to <see cref="PointwiseLogLikelihood.LooPit"/>. For continuous responses supply fresh independent draws.
    /// </param>
    /// <returns>
    /// A cumulative step curve of the original PIT values against the uniform diagonal. Points identify the leading
    /// contributions to the calibration test. The description counts Pareto k warnings.
    /// </returns>
    /// <remarks>
    /// <para>
    /// A count can tie many predictions. If 30% fall below it and 20% tie, a uniform draw of 0.4 puts the PIT at 0.30 +
    /// 0.4 × 0.20 = 0.38. Using the same random number for the correction keeps the placement within that tie
    /// consistent. For an observed range of counts, all predictions in that range count as ties. The figure leaves out the
    /// rows marked with <see cref="LooPitValue.HasNoTrials"/>.
    /// </para>
    /// <para>
    /// For a PIT value p, a draw count n and a uniform draw u, the test uses (n p + u) / (n + 1). The plot shows p. If
    /// you change the order of the values, move the uniforms with them. The correction is approximate for weighted or
    /// dependent draws. To identify the marked observations, call <c>values.CheckCalibration(draws, uniforms)</c>
    /// with the same inputs. Inspect Pareto k warnings separately for unreliable leave-one-out estimates.
    /// </para>
    /// </remarks>
    /// <example>
    /// Generate a uniform draw per observation and keep the array for the plot.
    /// <code language="csharp">
    /// using System;
    /// using System.Numerics.Tensors;
    /// using Axiotypic.Statistics.Bayesian;
    /// using Axiotypic.Statistics.Bayesian.Plot;
    /// using Axiotypic.Statistics.Modeling;
    ///
    /// int[] counts = [0, 1, 2, 1, 0, 3];
    /// var model = new Model();
    /// var rate = model.Parameter("rate", new Gamma(2, 1));
    /// model.Observe("events", new Poisson(rate), Response.Poisson(counts));
    /// var fit = model.Sample(new NutsOptions(10));
    /// var draws = fit.Chains * fit.Draws;
    /// var samples = new TensorSpan&lt;double&gt;(new double[draws * counts.Length],
    ///     [fit.Chains, fit.Draws, counts.Length]);
    /// model.Simulate(fit, 11)["events"].CopyDrawsTo(samples);
    /// var random = new Random(12);
    /// var uniforms = new double[counts.Length];
    /// for (int i = 0; i &lt; uniforms.Length; i++)
    /// {
    ///     uniforms[i] = random.NextDouble();
    /// }
    ///
    /// var values = model.LogLikelihood(fit, "events").LooPit(samples, uniforms);
    /// var figure = BayesPlots.Pit(values, draws, uniforms);
    /// </code>
    /// <code language="fsharp">
    /// open System
    /// open System.Numerics.Tensors
    /// open Axiotypic.Statistics.Bayesian
    /// open Axiotypic.Statistics.Bayesian.Plot
    /// open Axiotypic.Statistics.Modeling
    ///
    /// let counts = [| 0; 1; 2; 1; 0; 3 |]
    /// let model = Model()
    /// let rate = model.Parameter("rate", Gamma(2., 1.))
    /// model.Observe("events", Poisson(rate), Response.Poisson(ReadOnlySpan counts))
    /// let fit = model.Sample(NutsOptions(10UL))
    /// let draws = fit.Chains * fit.Draws
    /// let random = Random(12)
    /// let uniforms = Array.init counts.Length (fun _ -&gt; random.NextDouble())
    ///
    /// let looValues () =
    ///     let shape = ReadOnlySpan [| nativeint fit.Chains; nativeint fit.Draws; nativeint counts.Length |]
    ///     let buffer = Array.zeroCreate&lt;float&gt; (draws * counts.Length)
    ///     let samples = TensorSpan&lt;float&gt;(buffer, shape)
    ///     let simulated = model.Simulate(fit, 11UL)
    ///     simulated["events"].CopyDrawsTo(samples)
    ///     let predictions = ReadOnlyTensorSpan&lt;float&gt;(buffer, shape)
    ///     model.LogLikelihood(fit, "events").LooPit(predictions, ReadOnlySpan uniforms)
    ///
    /// let values = looValues ()
    /// let figure = BayesPlots.Pit(values, draws, ReadOnlySpan uniforms)
    /// </code>
    /// </example>
    /// <exception cref="ArgumentNullException"><paramref name="values"/> is null.</exception>
    /// <exception cref="ArgumentException">
    /// There are no values with trials, a unit occurs more than once or the number of uniforms differs from the number of values.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// The draw count is not positive or a PIT value or uniform lies outside [0, 1].
    /// </exception>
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

        return PitFigure(values.Where(row => !row.HasNoTrials).Select(row => row.Value).ToArray(), report,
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
            Mark.Line(unit, unit).WithKey("uniform").WithColor(Ink).WithDashes(LineDashes.Solid).WithTitle("Uniform"),
            steps.Line("pit").WithColor(Teal).WithLineWidth(2).WithDashes(LineDashes.Dashed).WithTitle("PIT"),
            Mark.Points(Column.Copy(marked), Column.Copy(marked.Select(distribution.CumulativeProbability).ToArray()))
                .WithKey("leading").WithColor(Accent).WithMarker(MarkerShape.Triangle).WithTitle("Leading observations"));
        var warnings = report.IsLeaveOneOut
            ? $" The check flagged {Count(report.ParetoWarnings.Count, "Pareto k warning")}."
            : "";
        var omitted = report.OmittedPositions.Count is var count and > 0
            ? $" The figure leaves out {Count(count, "observation")} without trials."
            : "";
        return UnitSquare(panel, "PIT value", "Cumulative fraction")
            .WithTitle(report.IsLeaveOneOut ? "Leave-one-out PIT values" : "Predictive PIT values")
            .WithDescription(
                $"The steps show the cumulative fraction of {Count(values.Length, "PIT value")} against the uniform diagonal. " +
                "Points mark the original values of the observations that contribute most to the calibration test, " +
                $"{marked.Length} in all.{omitted}{warnings}");
    }
}
