// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Numerics.Tensors;
using Axiotypic.Numerics.LinearAlgebra;
using Axiotypic.Numerics.Optimization;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics;
using Axiotypic.Statistics.Bayesian;
using Axiotypic.Statistics.Distributions;

namespace LaplaceTrial;

// Trial code for issue 591 and no part of any package. The model is the one that NUTS samples. Nothing here falls back to
// NUTS, and nothing repairs a fit that fails.

/// <summary>Why there is no fit. A warning about accuracy is separate, because it describes a fit that exists.</summary>
internal enum LaplaceFailure
{
    /// <summary>A search did not reach a point where the gradient is close enough to zero.</summary>
    Optimization,
    /// <summary>The second derivatives are unstable, or do not describe a peak.</summary>
    Curvature,
    /// <summary>The searches ended at different points.</summary>
    ConflictingModes,
}

internal sealed record LaplaceOptions
{
    /// <summary>Starting points in unconstrained coordinates. Without any, the only search starts at zero.</summary>
    internal IReadOnlyList<double[]> Starts { get; init; } = [];
    internal LbfgsOptions Search { get; init; } = new();

    /// <summary>Zero, then independent normal points. The seed makes the search repeatable.</summary>
    internal static IReadOnlyList<double[]> Dispersed(int coordinates, int extra, double scale, int seed)
    {
        var random = new Philox(seed);
        var starts = new List<double[]> { new double[coordinates] };
        for (var i = 0; i < extra; i++)
        {
            var point = new double[coordinates];
            NormalDistribution.Standard.Sample(point, random);
            starts.Add(Array.ConvertAll(point, z => scale * z));
        }

        return starts;
    }
}

/// <summary>One search for a peak. The gradient norm is the largest absolute derivative at the end.</summary>
internal sealed record ModeSearch(double[] Start, double[] End, SolverStatus Status, int Iterations, int Evaluations,
    double LogDensity, double GradientNorm);

/// <summary>Checks of the differences that give the precision. The first two are relative to the diagonal.</summary>
internal sealed record CurvatureReport(double[] Steps, double Asymmetry, double StepChange, double ReciprocalCondition);

/// <summary>A measured value beside its threshold. A value that is not finite also warns.</summary>
/// <param name="Name">The check.</param>
/// <param name="Value">The measured value.</param>
/// <param name="Threshold">The value from which the check warns.</param>
/// <param name="Where">The prediction or direction with the largest effect.</param>
internal sealed record LaplaceCheck(string Name, double Value, double Threshold, string Where)
{
    internal bool Warns => !(Value < Threshold);

    public override string ToString() => string.Create(CultureInfo.InvariantCulture,
        $"{(Warns ? "WARNING" : "quiet  ")} {Name}: {Value:G4}, threshold {Threshold:G4}, {Where}");
}

/// <summary>A direction in unconstrained coordinates, such as the predictors of one new row.</summary>
internal sealed record LinearDirection(string Name, double[] Weights);

/// <summary>Writes one probability per prediction from a point in unconstrained coordinates.</summary>
internal delegate void ProbabilityFunction(ReadOnlySpan<double> coordinates, Span<double> probabilities);

/// <summary>What happened, whether or not there is a fit.</summary>
internal sealed class LaplaceAttempt
{
    internal required IReadOnlyList<ModeSearch> Searches { get; init; }
    internal CurvatureReport? Curvature { get; init; }
    internal LaplaceFailure? Failure { get; init; }
    internal string? Reason { get; init; }
    /// <summary>The fit, or null after a failure. Only a fit can draw or predict.</summary>
    internal LaplaceFit? Fit { get; init; }

    [MemberNotNullWhen(true, nameof(Fit))]
    internal bool Succeeded => Fit is not null;

    internal LaplaceFit RequireFit() => Fit ?? throw new InvalidOperationException($"{Failure}: {Reason}");
}

/// <summary>A Gaussian around a peak of the log target in unconstrained coordinates.</summary>
internal sealed class LaplaceFit
{
    internal const string Label = "Laplace, local approximation";
    internal const double SkewThreshold = 0.002;
    internal const double SlopeThreshold = 1e-6;
    internal static readonly double WidthThreshold = Math.Log(1.25);

    // Distances are in standard deviations of the fitted Gaussian.
    private const double SameMode = 0.01;
    private const double ModeError = 1e-3;
    private const double CurvatureError = 1e-4;
    private const double MinimumReciprocalCondition = 1e-10;

    private readonly CompiledModel _model;
    private readonly CholeskyFactorization _factor;
    private readonly double[] _mode;
    private readonly double[] _slope;
    private readonly double _peak;
    private readonly double[] _workspace;

    private LaplaceFit(CompiledModel model, CholeskyFactorization factor, double[] mode, double[] slope, double peak,
        double[] workspace) => (_model, _factor, _mode, _slope, _peak, _workspace) = (model, factor, mode, slope, peak, workspace);

    /// <summary>Gets the peak in unconstrained coordinates. On the declared scale it need not be a mode or a mean.</summary>
    internal ReadOnlySpan<double> Mode => _mode;
    internal int CoordinateCount => _mode.Length;

    /// <summary>Searches from every start, checks the curvature and compares the ends of the searches.</summary>
    internal static LaplaceAttempt TryFit(CompiledModel model, LaplaceOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(model);
        options ??= new LaplaceOptions();
        var d = model.CoordinateCount;
        var workspace = new double[model.WorkspaceLength];
        double Loss(ReadOnlySpan<double> point, Span<double> gradient)
        {
            // The compiled target includes the log Jacobian of each transform once.
            var value = model.Evaluate(point, gradient, workspace);
            TensorPrimitives.Negate(gradient, gradient);
            return -value;
        }

        var starts = options.Starts.Count == 0 ? [new double[d]] : options.Starts;
        var searches = new ModeSearch[starts.Count];
        for (var i = 0; i < searches.Length; i++)
        {
            var result = Lbfgs.Minimize(Loss, starts[i], options.Search);
            searches[i] = new ModeSearch(starts[i], result.Point.ToArray(), result.Status, result.Iterations,
                result.Evaluations, -result.Value, result.GradientNorm);
        }

        LaplaceAttempt Fail(LaplaceFailure failure, string reason, CurvatureReport? curvature = null) =>
            new() { Searches = searches, Curvature = curvature, Failure = failure, Reason = reason };

        // A search that stops early might have been on its way to another peak, so it counts even if others converge.
        var stopped = Array.FindIndex(searches, search => search.Status != SolverStatus.Converged);
        if (stopped >= 0)
        {
            return Fail(LaplaceFailure.Optimization, string.Create(CultureInfo.InvariantCulture,
                $"Search {stopped + 1} of {searches.Length} stopped with {searches[stopped].Status} at gradient norm " +
                $"{searches[stopped].GradientNorm:G4}."));
        }

        var best = searches.MaxBy(search => search.LogDensity)!;
        var mode = best.End;
        // The width of each coordinate is not known yet. This step is too wide for one much narrower than 1e-4.
        var steps = Array.ConvertAll(mode, x => 1e-5 * Math.Max(1, Math.Abs(x)));
        if (Differences(Loss, mode, steps) is not { } first)
        {
            return Fail(LaplaceFailure.Curvature, "A derivative beside the peak is not finite.");
        }

        for (var j = 0; j < d; j++)
        {
            var diagonal = first[(j * d) + j];
            if (!(diagonal > 0))
            {
                return Fail(LaplaceFailure.Curvature, string.Create(CultureInfo.InvariantCulture,
                    $"The precision of coordinate {j} is {diagonal:G4}, so this is not a peak."));
            }

            // The second set of steps suits the width of each coordinate. A disagreement shows that neither can be trusted.
            steps[j] = 1e-3 / Math.Sqrt(diagonal);
        }

        if (Differences(Loss, mode, steps) is not { } precision)
        {
            return Fail(LaplaceFailure.Curvature, "A derivative beside the peak is not finite.");
        }

        var asymmetry = 0.0;
        var change = 0.0;
        for (var i = 0; i < d; i++)
        {
            for (var j = 0; j < d; j++)
            {
                var scale = Math.Sqrt(first[(i * d) + i] * first[(j * d) + j]);
                asymmetry = Math.Max(asymmetry, Math.Abs(precision[(i * d) + j] - precision[(j * d) + i]) / scale);
                change = Math.Max(change, Math.Abs(precision[(i * d) + j] - first[(i * d) + j]) / scale);
            }
        }

        for (var i = 0; i < d; i++)
        {
            for (var j = 0; j < i; j++)
            {
                precision[(i * d) + j] = precision[(j * d) + i] = (precision[(i * d) + j] + precision[(j * d) + i]) / 2;
            }
        }

        var report = new CurvatureReport(steps, asymmetry, change, double.NaN);
        if (!(asymmetry <= CurvatureError && change <= CurvatureError))
        {
            return Fail(LaplaceFailure.Curvature, string.Create(CultureInfo.InvariantCulture,
                $"The precision is unstable. Its relative asymmetry is {asymmetry:G4} and it changes by {change:G4} " +
                $"with the step. The limit is {CurvatureError:G4}. A predictor in large units can cause this."), report);
        }

        if (!CholeskyFactorization.TryCreate(new ReadOnlyTensorSpan<double>(precision, [d, d]), out var factor))
        {
            return Fail(LaplaceFailure.Curvature, "The precision is not positive definite, so this is not a peak.", report);
        }

        report = report with { ReciprocalCondition = factor.EstimateReciprocalConditionNumber() };
        if (!(report.ReciprocalCondition > MinimumReciprocalCondition))
        {
            return Fail(LaplaceFailure.Curvature, string.Create(CultureInfo.InvariantCulture,
                $"The reciprocal condition number of the precision is {report.ReciprocalCondition:G4}. Predictors in very " +
                $"different units can cause this."), report);
        }

        // The absolute tolerance of the search says nothing about its error relative to the width of the Gaussian.
        var slope = new double[d];
        var peak = -Loss(mode, slope);
        TensorPrimitives.Negate(slope, slope);
        var error = TensorPrimitives.Norm<double>(Solved(factor, slope));
        if (!(error <= ModeError))
        {
            return Fail(LaplaceFailure.Optimization, string.Create(CultureInfo.InvariantCulture,
                $"The search stopped about {error:G4} standard deviations from the peak."), report);
        }

        for (var i = 0; i < searches.Length; i++)
        {
            var distance = Distance(precision, mode, searches[i].End);
            if (!(distance <= SameMode))
            {
                return Fail(LaplaceFailure.ConflictingModes, string.Create(CultureInfo.InvariantCulture,
                    $"Search {i + 1} of {searches.Length} ended {distance:G4} standard deviations from the highest peak, " +
                    $"with a log density lower by {best.LogDensity - searches[i].LogDensity:G4}."), report);
            }
        }

        return new LaplaceAttempt
        {
            Searches = searches,
            Curvature = report,
            Fit = new LaplaceFit(model, factor, mode, slope, peak, workspace),
        };
    }

    // Column j holds central differences of the gradient along coordinate j. Null means that a value is not finite.
    private static double[]? Differences(ObjectiveGradient loss, double[] mode, double[] steps)
    {
        var d = mode.Length;
        var point = (double[])mode.Clone();
        var high = new double[d];
        var low = new double[d];
        var result = new double[d * d];
        for (var j = 0; j < d; j++)
        {
            point[j] = mode[j] + steps[j];
            var above = point[j];
            loss(point, high);
            point[j] = mode[j] - steps[j];
            var width = above - point[j];
            loss(point, low);
            point[j] = mode[j];
            for (var i = 0; i < d; i++)
            {
                result[(i * d) + j] = (high[i] - low[i]) / width;
            }
        }

        return Array.TrueForAll(result, double.IsFinite) ? result : null;
    }

    private static double[] Solved(CholeskyFactorization factor, ReadOnlySpan<double> values)
    {
        var result = new double[values.Length];
        factor.SolveLower(values, result);
        return result;
    }

    private static double Distance(double[] precision, double[] mode, double[] point)
    {
        var d = mode.Length;
        var gap = new double[d];
        TensorPrimitives.Subtract(point, mode, gap);
        var sum = 0.0;
        for (var i = 0; i < d; i++)
        {
            sum += gap[i] * TensorPrimitives.Dot(precision.AsSpan(i * d, d), gap);
        }

        return Math.Sqrt(Math.Max(0, sum));
    }

    /// <summary>Independent draws from the Gaussian, with the values on the declared scale beside them.</summary>
    internal LaplaceDraws Draw(int count, int seed)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(count);
        var d = CoordinateCount;
        var positions = new double[checked(count * d)];
        var logDensities = new double[count];
        NormalDistribution.Standard.Sample(positions, new Philox(seed));
        for (var i = 0; i < count; i++)
        {
            var draw = positions.AsSpan(i * d, d);
            logDensities[i] = -0.5 * TensorPrimitives.SumOfSquares<double>(draw);
            _factor.SolveLower(draw, draw, transpose: true);
            TensorPrimitives.Add(draw, _mode, draw);
        }

        return new LaplaceDraws(_model.Parameters, positions, logDensities);
    }

    /// <summary>Weights draws from this fit by the density of the model over that of the Gaussian.</summary>
    /// <remarks>Each draw takes one evaluation of the model. The weights do not depend on the number of workers.</remarks>
    internal LaplaceWeights Weigh(LaplaceDraws draws, int workers = 1)
    {
        ArgumentNullException.ThrowIfNull(draws);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(workers);
        // Both log densities are relative to the peak. A draw outside the domain has a ratio of zero.
        var ratios = new double[draws.Count];
        Parallel.For(0, workers, new ParallelOptions { MaxDegreeOfParallelism = workers }, worker =>
        {
            var gradient = new double[CoordinateCount];
            var workspace = new double[_workspace.Length];
            var end = (int)((worker + 1L) * draws.Count / workers);
            for (var i = (int)((long)worker * draws.Count / workers); i < end; i++)
            {
                ratios[i] = _model.Evaluate(draws.Position(i), gradient, workspace) - _peak - draws.LogDensities[i];
            }
        });
        return LaplaceWeights.Create(ratios);
    }

    /// <summary>Gets the center and standard deviation of a linear combination of the coordinates.</summary>
    internal (double Center, double StandardDeviation) Project(ReadOnlySpan<double> weights) =>
        (TensorPrimitives.Dot(weights, _mode), TensorPrimitives.Norm<double>(Solved(_factor, weights)));

    /// <summary>Estimates how far skew moves the mean of each predicted probability.</summary>
    /// <remarks>
    /// The shift is −½ C ∇tr(C H), where H is the negative second derivative of the log target and C the covariance. It
    /// takes two gradients per coordinate. See docs/bayesian-laplace/screen.md for the derivation.
    /// </remarks>
    internal LaplaceCheck CheckSkew(ProbabilityFunction predict, int count)
    {
        const double Step = 0.1;
        var d = CoordinateCount;
        var sum = new double[d];
        var gradient = new double[d];
        var point = new double[d];
        var direction = new double[d];
        for (var j = 0; j < d; j++)
        {
            Axis(j, direction);
            for (var sign = -1; sign <= 1; sign += 2)
            {
                At(sign * Step, direction, point, gradient);
                for (var i = 0; i < d; i++)
                {
                    sum[i] += (gradient[i] - _slope[i]) / (2 * Step * Step);
                }
            }
        }

        if (!Array.TrueForAll(sum, double.IsFinite))
        {
            return new LaplaceCheck("Skew", double.NaN, SkewThreshold, "a gradient beside the peak is not finite");
        }

        // Differentiate the predictions along the shift, at a thousandth of a standard deviation.
        var shift = _factor.Solve(sum);
        var length = TensorPrimitives.Norm<double>(Solved(_factor, sum));
        var scale = length > 0 ? 1e-3 / length : 0;
        var high = new double[count];
        var low = new double[count];
        TensorPrimitives.MultiplyAdd(shift, scale, _mode, point);
        predict(point, high);
        TensorPrimitives.MultiplyAdd(shift, -scale, _mode, point);
        predict(point, low);
        var total = 0.0;
        var largest = 0.0;
        var row = 0;
        for (var i = 0; i < count; i++)
        {
            var change = scale > 0 ? (high[i] - low[i]) / (2 * scale) : 0;
            total += Math.Abs(change);
            if (Math.Abs(change) > Math.Abs(largest))
            {
                (largest, row) = (change, i);
            }
        }

        return new LaplaceCheck("Skew, mean absolute shift in probability", total / count, SkewThreshold,
            string.Create(CultureInfo.InvariantCulture, $"largest for prediction {row} at {100 * largest:+0.000;-0.000;0} points"));
    }

    /// <summary>Compares the log target with the Gaussian on both sides of the peak along each direction.</summary>
    /// <remarks>
    /// The first check is the average departure at three standard deviations. The second is the increase in the outward
    /// slope from three to eight. Each direction takes four gradients.
    /// </remarks>
    internal LaplaceCheck[] CheckTails(params ReadOnlySpan<LinearDirection> requested)
    {
        var d = CoordinateCount;
        var direction = new double[d];
        var point = new double[d];
        var gradient = new double[d];
        var width = (Value: double.NegativeInfinity, Where: "");
        var rise = (Value: double.NegativeInfinity, Where: "");
        for (var j = 0; j < d; j++)
        {
            Axis(j, direction);
            Line($"fitted direction {j + 1} of {d}, mostly {NameOf(direction)}");
        }

        foreach (var request in requested)
        {
            // One standard deviation of the prediction, along the line that moves it most.
            _factor.Solve(request.Weights, direction);
            var scale = Math.Sqrt(TensorPrimitives.Dot(request.Weights, direction));
            if (!(scale > 0))
            {
                throw new ArgumentException($"Direction '{request.Name}' has no weight.", nameof(requested));
            }

            TensorPrimitives.Divide(direction, scale, direction);
            Line($"requested direction '{request.Name}'");
        }

        return
        [
            new LaplaceCheck("Paired tails, average log departure at 3 SD", width.Value, WidthThreshold, width.Where),
            // The rule is an increase of more than the threshold, so equality stays quiet.
            new LaplaceCheck("Paired tails, rise in outward slope from 3 to 8 SD", rise.Value,
                Math.BitIncrement(SlopeThreshold), rise.Where),
        ];

        void Line(string where)
        {
            var even = 0.0;
            for (var sign = -1; sign <= 1; sign += 2)
            {
                even += (At(3 * sign, direction, point, gradient) - _peak + 4.5) / 2;
                var near = sign * TensorPrimitives.Dot(gradient, direction);
                At(8 * sign, direction, point, gradient);
                Update(ref rise, (sign * TensorPrimitives.Dot(gradient, direction)) - near, where);
            }

            Update(ref width, Math.Abs(even), where);
        }

        // A value that is not finite stays, so that it cannot hide behind a later direction.
        static void Update(ref (double Value, string Where) worst, double value, string where)
        {
            if (!double.IsNaN(worst.Value) && !(value <= worst.Value))
            {
                worst = (value, where);
            }
        }
    }

    /// <summary>Says what to do after the checks. A quiet result is no evidence of accuracy.</summary>
    internal static string Advice(params ReadOnlySpan<LaplaceCheck> checks)
    {
        foreach (var check in checks)
        {
            if (check.Warns)
            {
                return "A check warns. Sample the same compiled model with NUTS before you use these predictions.";
            }
        }

        return "No check warns, but none can rule out a narrow or distant peak. Sample with NUTS before a decision that " +
            "depends on tails. If the model could have several peaks, also search from dispersed starts.";
    }

    // One standard deviation along column j of L⁻ᵀ. The outer products of the columns sum to the covariance.
    private void Axis(int j, double[] direction)
    {
        Array.Clear(direction);
        direction[j] = 1;
        _factor.SolveLower(direction, direction, transpose: true);
    }

    private double At(double distance, double[] direction, double[] point, double[] gradient)
    {
        TensorPrimitives.MultiplyAdd(direction, distance, _mode, point);
        return _model.Evaluate(point, gradient, _workspace);
    }

    private string NameOf(double[] direction)
    {
        var index = TensorPrimitives.IndexOfMaxMagnitude<double>(direction);
        var block = _model.Parameters.First(p => index >= p.Offset && index < p.Offset + p.Length);
        return block.Length == 1 ? block.Name : $"{block.Name}[{index - block.Offset}]";
    }
}

/// <summary>Independent draws from the fitted Gaussian. They have no chains, so they have no chain diagnostics.</summary>
internal sealed class LaplaceDraws
{
    private readonly IReadOnlyList<ModelParameter> _parameters;
    private readonly double[] _positions;
    private readonly int _coordinates;

    private readonly double[] _logDensities;

    internal LaplaceDraws(IReadOnlyList<ModelParameter> parameters, double[] positions, double[] logDensities) =>
        (_parameters, _positions, _logDensities, _coordinates) =
            (parameters, positions, logDensities, positions.Length / logDensities.Length);

    internal int Count => _logDensities.Length;

    /// <summary>Gets the log density of the Gaussian at each draw, relative to its peak.</summary>
    internal ReadOnlySpan<double> LogDensities => _logDensities;

    /// <summary>Gets every draw in unconstrained coordinates, one after another.</summary>
    internal ReadOnlySpan<double> Positions => _positions;

    /// <summary>Gets one joint draw in unconstrained coordinates.</summary>
    internal ReadOnlySpan<double> Position(int draw) => _positions.AsSpan(draw * _coordinates, _coordinates);

    /// <summary>Returns the draws of one element on the declared scale.</summary>
    internal double[] Values(string name, int element = 0)
    {
        var block = _parameters.First(p => p.Name == name);
        var transform = block.TransformAt(element);
        var (lower, upper) = (block.LowerBoundAt(element) ?? 0, block.UpperBoundAt(element) ?? 1);
        var result = new double[Count];
        for (var i = 0; i < Count; i++)
        {
            var z = _positions[(i * _coordinates) + block.Offset + element];
            result[i] = transform switch
            {
                ParameterTransform.Identity => z,
                ParameterTransform.Log => Math.Exp(z),
                ParameterTransform.Logit => LogisticPredictions.Sigmoid(z),
                ParameterTransform.ScaledLogit => Between(lower, upper, z),
                _ => throw new NotSupportedException($"The trial does not support {transform}."),
            };
            // The library also rejects a positive value that rounds to zero.
            if (!double.IsFinite(result[i]) || (transform == ParameterTransform.Log && result[i] == 0))
            {
                throw new ArithmeticException($"Draw {i} of '{name}' is out of range.");
            }
        }

        return result;
    }

    // The same steps as the library. Measure from the nearer bound, so that a small distance from it survives.
    private static double Between(double lower, double upper, double z)
    {
        if (z == 0)
        {
            var sum = lower + upper;
            return double.IsFinite(sum) ? sum / 2 : (lower / 2) + (upper / 2);
        }

        // The width of finite bounds can overflow. Halve each bound first in that case.
        var width = upper - lower;
        var (scale, share) = double.IsFinite(width) ? (width, 1) : ((0.5 * upper) - (0.5 * lower), 2);
        var r = Math.Exp(-0.5 * Math.Abs(z));
        var distance = share * r / (1 + (r * r));
        return z > 0 ? Math.FusedMultiplyAdd(-scale * r, distance, upper) : Math.FusedMultiplyAdd(scale * r, distance, lower);
    }

    /// <summary>One line per element, each with the label of the method.</summary>
    internal IEnumerable<string> Summary(double level = 0.9)
    {
        foreach (var block in _parameters)
        {
            for (var i = 0; i < block.Length; i++)
            {
                var values = Values(block.Name, i);
                var tail = (1 - level) / 2;
                yield return string.Create(CultureInfo.InvariantCulture,
                    $"{(block.Length == 1 ? block.Name : $"{block.Name}[{i}]"),-14}" +
                    $"{Stats.Mean<double>(values),9:F4} {Stats.StandardDeviation<double>(values),8:F4} " +
                    $"{Stats.Quantile<double>(values, tail),8:F4} {Stats.Quantile<double>(values, 1 - tail),8:F4} " +
                    $" {LaplaceFit.Label}");
            }
        }
    }
}

/// <summary>Approximate means and equal-tailed intervals, one per prediction.</summary>
internal sealed record ApproximateProbabilities(string Method, double Level, double[] Means, double[] Lower, double[] Upper);

/// <summary>Probabilities of success at new rows of a logistic regression.</summary>
/// <remarks>Each row holds the predictors in the order of the coefficients. Every coefficient must be its own coordinate.</remarks>
internal sealed class LogisticPredictions
{
    // The trapezoidal rule on this range converges geometrically for a smooth integrand that is zero at both ends. See
    // Trefethen and Weideman (2014), https://doi.org/10.1137/130932132. The error is about exp(−2π²/(h σ)) at spacing h,
    // because the inverse logit has poles at ±πi. These settings keep it below 1e−13.
    private const double Range = 10;
    private const int Panels = 64;
    private const double PanelsPerDeviation = 32;

    private static readonly double[] s_weights = [.. Enumerable.Range(0, Panels + 1)
        .Select(i => 2 * Range / Panels * NormalDistribution.Standard.Density((2 * Range * i / Panels) - Range))];
    private readonly double[] _design;
    private readonly int _columns;
    private readonly int _offset;

    internal LogisticPredictions(double[] design, ModelParameter coefficients)
    {
        ArgumentNullException.ThrowIfNull(design);
        ArgumentNullException.ThrowIfNull(coefficients);
        if (design.Length == 0 || design.Length % coefficients.Length != 0)
        {
            throw new ArgumentException("Supply whole rows.", nameof(design));
        }

        if (Enumerable.Range(0, coefficients.Length).Any(i => coefficients.TransformAt(i) != ParameterTransform.Identity))
        {
            throw new ArgumentException("A bounded coefficient is not linear in its coordinate.", nameof(coefficients));
        }

        (_design, _columns, _offset) = (design, coefficients.Length, coefficients.Offset);
    }

    internal int Count => _design.Length / _columns;

    internal static double Sigmoid(double value) => 1 / (1 + Math.Exp(-value));

    internal ReadOnlySpan<double> Row(int index) => _design.AsSpan(index * _columns, _columns);

    /// <summary>Returns a row as a direction in all the coordinates of the model.</summary>
    internal LinearDirection Direction(int row, int coordinates)
    {
        var weights = new double[coordinates];
        Row(row).CopyTo(weights.AsSpan(_offset));
        return new LinearDirection($"row {row}", weights);
    }

    /// <summary>The probabilities at one point, for the skew check.</summary>
    internal void Evaluate(ReadOnlySpan<double> coordinates, Span<double> probabilities)
    {
        var beta = coordinates.Slice(_offset, _columns);
        for (var i = 0; i < Count; i++)
        {
            probabilities[i] = Sigmoid(TensorPrimitives.Dot(Row(i), beta));
        }
    }

    /// <summary>Integrates over the Gaussian for each row, with no draws. Rows are separate, so this says nothing about
    /// several of them together.</summary>
    internal ApproximateProbabilities Integrate(LaplaceFit fit, double level = 0.9)
    {
        var quantile = NormalDistribution.Standard.Quantile((1 + level) / 2);
        var result = Empty($"{LaplaceFit.Label}, integrated", level);
        var weights = new double[fit.CoordinateCount];
        for (var i = 0; i < Count; i++)
        {
            Row(i).CopyTo(weights.AsSpan(_offset));
            var (center, sd) = fit.Project(weights);
            result.Means[i] = Mean(center, sd);
            result.Lower[i] = Sigmoid(center - (quantile * sd));
            result.Upper[i] = Sigmoid(center + (quantile * sd));
        }

        return result;
    }

    /// <summary>Gets the mean of the inverse logit of a normal variable.</summary>
    internal static double Mean(double center, double sd)
    {
        var panels = Math.Max(Panels, 2 * (int)Math.Ceiling(PanelsPerDeviation * sd / 2));
        var sum = 0.0;
        for (var i = 0; i <= panels; i++)
        {
            var z = (2 * Range * i / panels) - Range;
            var weight = panels == Panels ? s_weights[i] : 2 * Range / panels * NormalDistribution.Standard.Density(z);
            sum += weight * Sigmoid(center + (sd * z));
        }

        return sum;
    }

    private ApproximateProbabilities Empty(string method, double level) =>
        new(method, level, new double[Count], new double[Count], new double[Count]);
}
