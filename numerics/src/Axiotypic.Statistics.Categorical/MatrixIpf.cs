// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics.LinearAlgebra;
using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Regression;

namespace Axiotypic.Statistics.Categorical;

/// <summary>Fits positive means to products of design columns with counts (Christensen, §10.5.2).</summary>
/// <remarks>https://doi.org/10.1007/978-3-031-69038-9. Each step adds a multiple of a column to the
/// log means. For extreme offsets the starting point removes the part in the design's column space.
/// A failed iteration does not prove infeasibility.</remarks>
public static class MatrixIpf
{
    /// <summary>Cycles through indicator columns by multiplying selected means by the target over the fitted sum.</summary>
    /// <exception cref="ArgumentException">A column contains a value other than zero or one.</exception>
    public static MatrixFit Fit(SufficientStatistics problem, IpfOptions? options = null, CancellationToken cancellationToken = default) =>
        Solve(problem, options ?? new(), false, cancellationToken);

    /// <summary>Matches signed or scored columns by bracketing and solving each increasing score equation.</summary>
    public static MatrixFit FitCoordinates(SufficientStatistics problem, IpfOptions? options = null,
        CancellationToken cancellationToken = default) => Solve(problem, options ?? new(), true, cancellationToken);

    private static MatrixFit Solve(SufficientStatistics problem, IpfOptions options, bool coordinate, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(problem);
        options.Validate();
        token.ThrowIfCancellationRequested();
        var design = problem.Design;
        int rows = design.RowCount, width = design.ColumnCount;
        var bytes = TableWorkspace.Estimate(rows, rows, width, 0);
        var sweeps = 0;
        var error = double.NaN;
        MatrixFit Fail(MarginFitError reason) => new(coordinate, bytes, reason, [], sweeps, error);

        if (bytes is null || bytes > options.MaxWorkspaceBytes)
            return Fail(MarginFitError.WorkspaceLimit);

        var columns = new double[width][];
        var targets = problem.Targets.ToArray();
        for (var j = 0; j < width; j++)
        {
            token.ThrowIfCancellationRequested();
            var x = columns[j] = new double[rows];
            for (var i = 0; i < rows; i++)
            {
                x[i] = design[i, j];
                if (!coordinate && x[i] is not (0 or 1))
                    throw new ArgumentException("Use FitCoordinates for nonbinary columns.", nameof(problem));
            }

            var scale = Math.Abs(TensorPrimitives.MaxMagnitude<double>(x));
            if (scale == 0)
            {
                if (targets[j] != 0)
                    return Fail(MarginFitError.ImpossibleTotal);
                continue;
            }

            TensorPrimitives.Divide<double>(x, scale, x);
            targets[j] /= scale;
            if (!double.IsFinite(targets[j]))
                return Fail(MarginFitError.ImpossibleTotal);
            if ((x.Min() >= 0 && targets[j] <= 0) || (x.Max() <= 0 && targets[j] >= 0))
                return Fail(targets[j] == 0 ? MarginFitError.EmptySlice : MarginFitError.ImpossibleTotal);
        }

        // Xᵀn must satisfy the same column dependencies as every row of X, independently of the
        // requested stopping tolerance. Numerical rank alone cannot prove infeasibility.
        var basis = DesignRank.Find(design);
        if (basis.Rank < width && !basis.IsEstimable(Contrast.Linear(design.Schema, problem.Targets)))
            return Fail(MarginFitError.NotConverged);

        // As in MarginModel, bound the perturbation that removes the remaining score errors. A tiny mean
        // can otherwise pass the stopping test while the iterates converge to a boundary.
        var rank = basis.IndependentColumns;
        var minSingular = double.PositiveInfinity;
        if (rank.Count != 0)
        {
            var values = new double[rows * rank.Count];
            for (var row = 0; row < rows; row++)
            {
                for (var j = 0; j < rank.Count; j++)
                    values[row * rank.Count + j] = columns[rank[j].Index][row];
            }

            var singular = SvdFactorization.ComputeSingularValues(new ReadOnlyTensorSpan<double>(values, [rows, rank.Count]));
            minSingular = TensorPrimitives.Min<double>(singular);
        }

        var logs = problem.Offset is null ? new double[rows] : problem.Offset.Values.ToArray();
        if (Math.Abs(TensorPrimitives.MaxMagnitude<double>(logs)) > Math.Log(double.MaxValue))
        {
            // A huge offset can absorb a whole coordinate update by rounding. Remove the part
            // in the design in extended precision before any log means are updated.
            var data = new WlsRows(logs, new double[rows], [.. Enumerable.Repeat(1.0, rows)], WlsReference.Functions, rows, null);
            var projection = WeightedLeastSquares.Create(design, [.. rank.Select(column => column.Index)], data, null, token);
            // An orthogonal residual cannot be longer than any possible vector of finite log means.
            var maxLength = -Math.Log(double.Epsilon) * Math.Sqrt(rows);
            if (projection is null || !(TensorPrimitives.Norm<double>(projection.Residuals) <= maxLength))
                return Fail(MarginFitError.NotConverged);
            logs = projection.Residuals;
        }

        var means = new double[rows];
        while (sweeps < options.MaxSweeps)
        {
            for (var j = 0; j < width; j++)
            {
                token.ThrowIfCancellationRequested();
                var x = columns[j];
                if (x.AsSpan().IndexOfAnyExcept(0.0) < 0)
                    continue;
                var step = coordinate ? Root(x, logs, targets[j]) : LogRatio(x, logs, targets[j]);
                if (!double.IsFinite(step))
                    return Fail(MarginFitError.NotConverged);
                for (var i = 0; i < rows; i++)
                    logs[i] += step * x[i];
            }

            sweeps++;
            for (var i = 0; i < rows; i++)
            {
                means[i] = Math.Exp(logs[i]);
                if (means[i] == 0 || !double.IsFinite(means[i]))
                    return Fail(MarginFitError.NotConverged);
            }

            error = 0;
            double largest = 0;
            for (var j = 0; j < width; j++)
            {
                // Subtract the target inside the compensated sum. Rounding the fitted total first
                // can erase the entire contribution of a cell whose mean must approach zero.
                DoubleDouble residual = -targets[j];
                var x = columns[j];
                for (var i = 0; i < rows; i++)
                    residual += (DoubleDouble)x[i] * means[i];
                var difference = Math.Abs(residual.High);
                largest = Math.Max(largest, difference);
                error = Math.Max(error, difference / Math.Max(1, Math.Abs(targets[j])));
            }

            if (error <= options.Tolerance && means.Min() > largest * Math.Sqrt(rank.Count) / minSingular)
                return new MatrixFit(coordinate, bytes, null, means, sweeps, error);
        }

        return Fail(MarginFitError.NotConverged);
    }

    private static double LogRatio(double[] x, double[] logs, double target)
    {
        var peak = double.NegativeInfinity;
        for (var i = 0; i < x.Length; i++)
        {
            if (x[i] != 0)
                peak = Math.Max(peak, logs[i]);
        }

        double sum = 0;
        for (var i = 0; i < x.Length; i++)
        {
            if (x[i] != 0)
                sum += Math.Exp(logs[i] - peak);
        }

        return Math.Log(target) - Math.Log(sum) - peak;
    }

    private static double Root(double[] x, double[] logs, double target)
    {
        double low = -1, high = 1;
        while (Evaluate(low).Score > 0 && double.IsFinite(low))
            low *= 2;
        while (Evaluate(high).Score < 0 && double.IsFinite(high))
            high *= 2;
        if (!double.IsFinite(low) || !double.IsFinite(high))
            return double.NaN;

        double step = 0;
        for (var iteration = 0; iteration < 100; iteration++)
        {
            var (score, slope) = Evaluate(step);
            if (score == 0)
                return step;
            if (score < 0)
                low = step;
            else
                high = step;
            var next = step - score / slope;
            if (next == step)
                return step;
            // Bisect when Newton makes little progress or loses the bracket.
            var guard = (high - low) / 8;
            step = slope > 0 && next > low + guard && next < high - guard ? next : low / 2 + high / 2;
        }

        return step;

        // Scale the equation and derivative together. Even a trial step far beyond the root need not overflow.
        (double Score, double Slope) Evaluate(double delta)
        {
            var peak = Math.Log(Math.Abs(target));
            for (var i = 0; i < x.Length; i++)
            {
                if (x[i] != 0)
                    peak = Math.Max(peak, logs[i] + delta * x[i]);
            }

            double score = target == 0 ? 0 : -Math.Sign(target) * Math.Exp(Math.Log(Math.Abs(target)) - peak), slope = 0;
            for (var i = 0; i < x.Length; i++)
            {
                if (x[i] == 0)
                    continue;
                var term = x[i] * Math.Exp(logs[i] + delta * x[i] - peak);
                score += term;
                slope += x[i] * term;
            }

            return (score, slope);
        }
    }
}
