// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using System.Runtime.CompilerServices;
using Axiotypic.Numerics.LinearAlgebra;
using Axiotypic.Numerics.Optimization;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>Why a trial fit gives no estimates.</summary>
internal enum BestFitFailure
{
    /// <summary>The model does not say what its observations are, or they do not depend on every parameter.</summary>
    Model,
    /// <summary>The searches and the Newton steps after them did not settle at a point.</summary>
    Search,
    /// <summary>The log likelihood does not fall in every direction from the best point.</summary>
    Flat,
    /// <summary>Points that are far apart have the same highest log likelihood.</summary>
    SeveralPeaks,
}

/// <summary>One element of a parameter on its declared scale. An estimate at an edge has no standard error.</summary>
/// <param name="Name">The name of the parameter.</param>
/// <param name="Value">The estimate.</param>
/// <param name="StandardError">The standard error, or null at an edge.</param>
/// <param name="NearEdge">Whether the usual 95% interval leaves the range, so that the standard error can mislead.</param>
internal sealed record BestFitEstimate(string Name, double Value, double? StandardError, bool NearEdge = false)
{
    internal bool AtEdge => StandardError is null;
}

/// <summary>Estimates, or the reason that there are none.</summary>
/// <param name="Failure">The reason, or null if there are estimates.</param>
/// <param name="Estimates">One per element, in the order of the coordinates.</param>
/// <param name="LogLikelihood">The log likelihood of the observations alone.</param>
/// <param name="Reached">How many searches ended at this log likelihood.</param>
internal sealed record BestFitAttempt(BestFitFailure? Failure, BestFitEstimate[] Estimates, double LogLikelihood = double.NaN,
    int Reached = 0)
{
    internal static BestFitAttempt Failed(BestFitFailure failure) => new(failure, []);
}

/// <summary>The trial method of docs/bayesian-best-fit.md. It is no part of any package.</summary>
/// <remarks>
/// It maximizes the log likelihood of the observations. A prior gives each parameter its range and the searches their
/// starting points, and has no other effect.
/// </remarks>
internal static class BestFitTrial
{
    internal const int Starts = 32;

    // Log likelihoods this close count as equal.
    private const double SameFit = 1e-6;
    // Estimates this close count as equal, in standard errors.
    private const double SamePoint = 0.01;
    // The limit on the reciprocal condition number of the curvature, after scaling its diagonal to one.
    private const double Flat = 1e-7;
    // The longest last step that counts as settled, in standard errors.
    private const double Settled = 1e-4;
    // The limit on the relative change of a curvature over one Newton step. At a peak the step is about zero, so nothing
    // changes. If the slope only fades away, as exp(−u) does, every step has a length near one and divides the curvature by e.
    private const double Fading = 0.05;

    /// <param name="model">The model, with a prior for every parameter.</param>
    /// <param name="starts">Starting points in unconstrained coordinates, or null to draw them from the prior.</param>
    /// <param name="seed">The seed of the draws from the prior.</param>
    /// <param name="count">How many starting points to draw from the prior.</param>
    internal static BestFitAttempt TryFit(Model model, IReadOnlyList<double[]>? starts = null, ulong seed = 1434,
        int count = Starts)
    {
        var declared = model.Compile();
        // AddLogDensity does not say whether a term describes the data. It leaves the list of priors empty.
        if (Priors(declared) is null || Observations(declared) is not { Length: > 0 } observations)
        {
            return BestFitAttempt.Failed(BestFitFailure.Model);
        }

        CompiledModel target;
        try
        {
            var total = observations.Select(factor => Functions.Sum(factor.Terms)).Aggregate((sum, next) => sum + next);
            target = new CompiledModel(total, declared.CoordinateCount, [.. declared.Parameters], [], null, [], [], new object());
        }
        catch (InvalidOperationException)
        {
            return BestFitAttempt.Failed(BestFitFailure.Model);
        }

        return Fit(target, starts ?? FromPrior(declared, seed, count));
    }

    private static List<double[]> FromPrior(CompiledModel model, ulong seed, int count)
    {
        var draws = model.SamplePrior(count, seed);
        var starts = new List<double[]>();
        for (var i = 0; i < count; i++)
        {
            var start = new double[model.CoordinateCount];
            foreach (var parameter in model.Parameters)
            {
                draws[parameter.Name].RestorePosition(0, i, start.AsSpan(parameter.Offset, parameter.Length));
            }

            starts.Add(start);
        }

        return starts;
    }

    private static BestFitAttempt Fit(CompiledModel target, IReadOnlyList<double[]> starts)
    {
        double Loss(ReadOnlySpan<double> point, Span<double> gradient)
        {
            var value = target.Evaluate(point, gradient);
            TensorPrimitives.Negate(gradient, gradient);
            return -value;
        }

        // The tolerance of a search is absolute, so its status depends on the units of the data. The Newton steps below judge
        // the best end instead.
        var ends = starts.Select(start => Lbfgs.Minimize(Loss, start)).Where(search => double.IsFinite(search.Value)).ToArray();
        if (ends.Length == 0)
        {
            return BestFitAttempt.Failed(BestFitFailure.Search);
        }

        // The first step corrects the end of the search. The second shows whether the curvature settles.
        var point = ends.MinBy(search => search.Value)!.Point.ToArray();
        if (Newton(Loss, point) is not { } first || Newton(Loss, first.Next) is not { } second
            || Newton(Loss, second.Next) is not { } third)
        {
            return BestFitAttempt.Failed(BestFitFailure.Flat);
        }

        var d = point.Length;
        point = second.Next;
        var value = Loss(point, new double[d]);
        var inside = Enumerable.Range(0, d)
            .Where(j => Math.Abs((third.Curvature[j * (d + 1)] / second.Curvature[j * (d + 1)]) - 1) <= Fading).ToArray();
        var errors = StandardErrors(third.Curvature, d, inside);
        if (Array.Exists(inside, j => !(Math.Abs(third.Next[j] - point[j]) <= Settled * errors[j])))
        {
            return BestFitAttempt.Failed(BestFitFailure.Search);
        }

        // A search that found the same fit elsewhere shows that the estimates are not the only ones.
        var reached = ends.Where(search => search.Value <= value + SameFit).ToArray();
        if (Array.Exists(reached, search =>
            Array.Exists(inside, j => Math.Abs(search.Point.Span[j] - point[j]) > SamePoint * errors[j])))
        {
            return BestFitAttempt.Failed(BestFitFailure.SeveralPeaks);
        }

        var estimates = target.Parameters.SelectMany(parameter => Enumerable.Range(0, parameter.Length).Select(element =>
        {
            var j = parameter.Offset + element;
            return Estimate(parameter, element, point[j], errors[j], rises: third.Next[j] > point[j]);
        })).ToArray();
        return new BestFitAttempt(null, estimates, -value, reached.Length);
    }

    // Goes to the peak of the parabola with the slope and the curvature at a point. Null means that the log likelihood does
    // not fall in every direction.
    private static (double[] Next, double[] Curvature)? Newton(ObjectiveGradient loss, double[] point)
    {
        var d = point.Length;
        var curvature = Curvature(loss, point, Array.ConvertAll(point, x => 1e-5 * Math.Max(1, Math.Abs(x))));
        if (Widths(curvature, d) is not { } rough)
        {
            return null;
        }

        // The second differences use a step that suits the width of each coordinate. An edge has no width.
        curvature = Curvature(loss, point, [.. rough.Zip(point, (width, x) => 1e-3 * Math.Min(width, Math.Max(1, Math.Abs(x))))]);
        if (Widths(curvature, d) is not { } widths)
        {
            return null;
        }

        var scaled = new double[d * d];
        for (var i = 0; i < d; i++)
        {
            for (var j = 0; j < d; j++)
            {
                scaled[(i * d) + j] = curvature[(i * d) + j] * (widths[i] * widths[j]);
            }
        }

        if (!Array.TrueForAll(scaled, double.IsFinite)
            || !CholeskyFactorization.TryCreate(new ReadOnlyTensorSpan<double>(scaled, [d, d]), out var factor)
            || factor.EstimateReciprocalConditionNumber() < Flat)
        {
            return null;
        }

        var step = new double[d];
        loss(point, step);
        TensorPrimitives.Multiply(step, widths, step);
        factor.SolveLower(step, step);
        factor.SolveLower(step, step, transpose: true);
        TensorPrimitives.Multiply(step, widths, step);
        TensorPrimitives.Subtract(point, step, step);
        return (step, curvature);
    }

    // The width of the peak along each coordinate while the others stay fixed.
    private static double[]? Widths(double[] curvature, int d)
    {
        var widths = Enumerable.Range(0, d).Select(j => 1 / Math.Sqrt(curvature[j * (d + 1)])).ToArray();
        return Array.TrueForAll(widths, width => width > 0 && double.IsFinite(width)) ? widths : null;
    }

    // Second derivatives from differences of the slopes, one row after another.
    private static double[] Curvature(ObjectiveGradient loss, double[] center, double[] steps)
    {
        var d = center.Length;
        var differences = new double[d * d];
        var high = new double[d];
        var low = new double[d];
        for (var j = 0; j < d; j++)
        {
            var point = (double[])center.Clone();
            point[j] = center[j] + steps[j];
            var width = point[j];
            loss(point, high);
            point[j] = center[j] - steps[j];
            width -= point[j];
            loss(point, low);
            for (var i = 0; i < d; i++)
            {
                // The average of the two halves is symmetric.
                var half = (high[i] - low[i]) / (2 * width);
                differences[(i * d) + j] += half;
                differences[(j * d) + i] += half;
            }
        }

        return differences;
    }

    private static double?[] StandardErrors(double[] curvature, int d, int[] inside)
    {
        var errors = new double?[d];
        var k = inside.Length;
        if (k == 0)
        {
            return errors;
        }

        // Every part of a positive definite matrix is positive definite.
        var part = inside.SelectMany(i => inside.Select(j => curvature[(i * d) + j])).ToArray();
        var factor = CholeskyFactorization.Create(new ReadOnlyTensorSpan<double>(part, [k, k]));
        for (var i = 0; i < k; i++)
        {
            var unit = new double[k];
            unit[i] = 1;
            factor.SolveLower(unit, unit);
            errors[inside[i]] = TensorPrimitives.Norm<double>(unit);
        }

        return errors;
    }

    private static BestFitEstimate Estimate(ModelParameter parameter, int element, double coordinate, double? error, bool rises)
    {
        var transform = parameter.TransformAt(element);
        var bounds = parameter.SupportAt(element).Bounds;
        double At(double u) => VariableDraws.FromCoordinate(u, transform, bounds);
        var (lower, upper) = transform switch
        {
            ParameterTransform.Log => (0, double.PositiveInfinity),
            ParameterTransform.Logit => (0, 1),
            ParameterTransform.ScaledLogit => (bounds!.Value.Lower, bounds.Value.Upper),
            _ => (double.NegativeInfinity, double.PositiveInfinity),
        };
        if (error is null)
        {
            return new BestFitEstimate(parameter.Name, rises ? upper : lower, null);
        }

        // The slope of the declared scale along the coordinate.
        const double H = 1e-5;
        var slope = transform == ParameterTransform.Identity ? 1 : (At(coordinate + H) - At(coordinate - H)) / (2 * H);
        var value = At(coordinate);
        var half = 1.96 * error.Value * slope;
        return new BestFitEstimate(parameter.Name, value, error * slope, value - half < lower || value + half > upper);
    }

    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "_observations")]
    private static safe extern ref ObservedFactor[] Observations(CompiledModel model);

    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "_priors")]
    private static safe extern ref ParameterPrior[]? Priors(CompiledModel model);
}
