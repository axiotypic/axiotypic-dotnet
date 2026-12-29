// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;
using System.Numerics;
using System.Numerics.Tensors;
using Axiotypic.Numerics;
using Axiotypic.Numerics.LinearAlgebra;
using Axiotypic.Numerics.Serialization;
using Axiotypic.Numerics.Statistics;

namespace Axiotypic.Learning;

// Coefficients in input order with the intercept first. Keep each group's
// fraction for scoring if rounding the slopes would lose information.
internal sealed class RidgeCoefficients
{
    private readonly (ExactProductSum Numerator, ExactProductSum Denominator)[]? _fractions;
    private readonly double[] _coefficients;
    private readonly ScaledLinearSolution? _fast;
    private readonly DeferredSolve? _retry;
    private readonly DeferredSolve? _exactRetry;
    private readonly bool _interceptResolved;

    // Made by the first query that needs it. Two threads can both make it, with the same result.
    private int[]? _denominatorOf;

    private RidgeCoefficients(double[] coefficients, RidgeStatistics statistics)
    {
        _coefficients = coefficients;
        _fast = new ScaledLinearSolution(coefficients, exponents: null);
        _retry = new DeferredSolve(statistics, requireExact: false);
    }

    private RidgeCoefficients((ExactProductSum Numerator, ExactProductSum Denominator)[] fractions,
        RidgeStatistics? retry, bool interceptResolved, RidgeStatistics? exactRetry)
    {
        _interceptResolved = interceptResolved;
        if (retry is null)
        {
            _fractions = fractions;
            if (exactRetry is not null)
            {
                _exactRetry = new DeferredSolve(exactRetry, requireExact: true);
            }
        }
        else
        {
            _retry = new DeferredSolve(retry, requireExact: false);
        }

        _coefficients = new double[fractions.Length];
        var fullPrecision = true;
        for (var j = 0; j < fractions.Length; j++)
        {
            var (numerator, denominator) = fractions[j];
            var value = DenseMatrix.CheckResult(numerator.GetSum(denominator));
            _coefficients[j] = value;
            fullPrecision &= double.IsNormal(value) || numerator.MagnitudeExponent == int.MinValue;
        }

        if (fullPrecision)
        {
            _fast = new ScaledLinearSolution(_coefficients, exponents: null);
        }
    }

    // Restores a snapshot. A solution with sums beside it can need a second, exact solve.
    internal RidgeCoefficients(in Snapshot snapshot)
    {
        _coefficients = snapshot.Coefficients;
        _interceptResolved = snapshot.InterceptResolved;
        _fractions = snapshot.Solution;
        if (snapshot.FastPath)
        {
            _fast = new ScaledLinearSolution(_coefficients, exponents: null);
        }

        if (snapshot.Statistics is { } statistics)
        {
            var solve = new DeferredSolve(statistics, requireExact: _fractions is not null);
            (_retry, _exactRetry) = _fractions is null ? (solve, null) : ((DeferredSolve?)null, solve);
        }
    }

    // Everything that a prediction can depend on. Solution or Statistics is present, or both.
    internal readonly record struct Snapshot(double[] Coefficients, bool FastPath, bool InterceptResolved,
        (ExactProductSum Numerator, ExactProductSum Denominator)[]? Solution, RidgeStatistics? Statistics);

    // Take the most exact solution that exists now, and the statistics only if a later query could still
    // need them. Another thread can finish a solve meanwhile. Each object that this reads is complete and
    // never changes, so the snapshot gives the same predictions either way.
    internal Snapshot TakeSnapshot()
    {
        var latest = this;
        RidgeStatistics? statistics = null;
        while (statistics is null && (latest._retry ?? latest._exactRetry) is { } solve)
        {
            statistics = solve.Pending;
            latest = statistics is null ? solve.Value : latest;
        }

        return new Snapshot(_coefficients, _fast is not null, _interceptResolved, latest._fractions, statistics);
    }

    // A fast solution stores every nonzero slope as a normal double.
    internal bool RequiresRefinement => _fast is null;

    internal double Intercept => _coefficients[0];
    internal ReadOnlySpan<double> Slopes => _coefficients.AsSpan(1);

    internal static RidgeCoefficients FromConstant(RidgeColumns groups, ExactProductSum interceptNumerator,
        ExactProductSum denominator) =>
        FromGroupSlopes(groups, interceptNumerator, denominator, [], null, interceptResolved: true);

    internal static RidgeCoefficients FromGroupSlopes(RidgeColumns groups, ExactProductSum interceptNumerator,
        ExactProductSum interceptDenominator, (ExactProductSum Numerator, ExactProductSum Denominator)[] groupSlopes,
        RidgeStatistics? retry, bool interceptResolved, RidgeStatistics? exactRetry = null)
    {
        var fractions = new (ExactProductSum Numerator, ExactProductSum Denominator)[groups.FeatureCount + 1];
        fractions[0] = (interceptNumerator, interceptDenominator);
        for (var j = 0; j < groups.FeatureCount; j++)
        {
            var group = groups.Group(j);
            ref var fraction = ref fractions[j + 1];
            if (group < 0 || groupSlopes.Length == 0)
            {
                fraction = fractions[0];
                fraction.Numerator.Multiply(groups.Constant(j));
            }
            else
            {
                fraction = groupSlopes[group];
                groups.ExpandSlope(j, ref fraction.Numerator);
            }
        }

        return new RidgeCoefficients(fractions, retry, interceptResolved, exactRetry);
    }

    internal static RidgeCoefficients Expand(MultipleLinearRegressionPredictor predictor, RidgeStatistics statistics)
    {
        var groups = statistics.Groups;
        if (groups.Representatives is null)
        {
            // For a penalized intercept, the first predictor slope is the intercept.
            var coefficients = new double[groups.Count + 1];
            coefficients[0] = predictor.Intercept;
            predictor.Slopes.CopyTo(coefficients.AsSpan(predictor.HasIntercept ? 1 : 0));
            return new RidgeCoefficients(coefficients, statistics);
        }

        return FromGroupSlopes(predictor, groups, PredictorSlopes(predictor, groups), statistics);
    }

    internal static RidgeCoefficients FromGroupSlopes(MultipleLinearRegressionPredictor predictor, RidgeColumns groups,
        (ExactProductSum Numerator, ExactProductSum Denominator)[] groupSlopes, RidgeStatistics? retry)
    {
        // Recover the intercept with the same origins and both response parts as
        // the solver. Rounding it here can destroy predictions near a large origin.
        var intercept = predictor.HasIntercept
            ? predictor.ExactPrediction(new double[groups.Count])
            : predictor.ExactSlope(0);
        intercept.Multiply(1, groups.InterceptShift);
        return FromGroupSlopes(groups, intercept, groups.ConstantNormSquared, groupSlopes, retry,
            interceptResolved: false);
    }

    internal static (ExactProductSum Numerator, ExactProductSum Denominator)[] PredictorSlopes(
        MultipleLinearRegressionPredictor predictor, RidgeColumns groups)
    {
        var slopes = new (ExactProductSum, ExactProductSum)[groups.Count];
        for (var group = 0; group < groups.Count; group++)
        {
            var total = predictor.ExactSlope(group + (predictor.HasIntercept ? 0 : 1));
            // Store w/Q to match the fractions supplied by exact refinement.
            slopes[group] = (total, groups.GroupNormSquared(group));
        }

        return slopes;
    }

    internal void Predict(in ReadOnlyTensorSpan<double> features, Span<double> destination)
    {
        var columns = _coefficients.Length;
        var workspace = ArrayPool<double>.Shared.Rent(columns);
        try
        {
            var row = workspace.AsSpan(0, columns);
            row[0] = 1;
            ExactWorkspace? exact = null;
            for (var i = 0; i < destination.Length; i++)
            {
                DenseData.CopyRow(features, i, row[1..]);
                destination[i] = PredictExpanded(row, ref exact);
            }
        }
        finally
        {
            ArrayPool<double>.Shared.Return(workspace);
        }
    }

    private double PredictExpanded(ReadOnlySpan<double> row, ref ExactWorkspace? workspace)
    {
        if (_fast is not null && _fast.TryDotFast(row, 1, out var result))
        {
            return result;
        }

        // At the origin no slope contributes. Check the inputs themselves
        // because nonzero contributions can also produce a rounded zero.
        if (_interceptResolved && TensorPrimitives.MaxMagnitude(row[1..]) == 0)
        {
            return Intercept;
        }

        // A query can be the first place two estimates cancel. Recompute
        // from the exact statistics before forming the dot product.
        return (_retry?.Value ?? this).PredictRefined(row, ref workspace);
    }

    private double PredictRefined(ReadOnlySpan<double> row, ref ExactWorkspace? workspace)
    {
        if (_exactRetry is { Pending: null })
        {
            return _exactRetry.Value.PredictRefined(row, ref workspace);
        }

        // A slope can round to zero or opposing products can erase the intercept.
        workspace ??= new ExactWorkspace(row.Length);
        var (sum, divisor) = ExactTotal(row, workspace);
        var divisorSum = ExactProductSum.FromFixedPoint(divisor, 0);
        if (_exactRetry is null)
        {
            return sum.GetSum(divisorSum);
        }

        return RidgeNormalEquations.TryRoundPrediction(sum, divisorSum, out var result)
            ? result : _exactRetry.Value.PredictRefined(row, ref workspace);
    }

    // When large effects cancel within one group, neither the rounded slopes nor rounded feature
    // differences suffice. Use the same fractions and summation as a refined prediction, without the intercept.
    internal double GroupEffect(in ReadOnlyTensorSpan<double> features, int row, ReadOnlySpan<int> columns,
        ReadOnlySpan<(double Center, double Remainder)> means)
    {
        var solution = _retry?.Value ?? this;
        if (solution._exactRetry is { Pending: null } exact)
        {
            solution = exact.Value;
        }

        var workspace = new ExactWorkspace(columns.Length);
        var denominators = solution._denominatorOf ??= FindDenominators(solution._fractions!);
        var count = 0;
        foreach (var column in columns)
        {
            var (center, remainder) = means[column];
            var delta = ExactProductSum.Difference(features[row, column], center);
            delta.AddProduct(-1, remainder);
            var (term, denominator) = solution._fractions![column + 1];
            term.Multiply(delta);
            workspace.Add(term, denominator, denominators[column + 1], ref count);
        }

        var (sum, divisor) = SumTerms(workspace, count);
        var divisorSum = ExactProductSum.FromFixedPoint(divisor, 0);
        if (solution._exactRetry is null)
        {
            return sum.GetSum(divisorSum);
        }

        return RidgeNormalEquations.TryRoundPrediction(sum, divisorSum, out var result)
            ? result : solution._exactRetry.Value.GroupEffect(features, row, columns, means);
    }

    private (ExactProductSum Sum, BigInteger Divisor) ExactTotal(ReadOnlySpan<double> row, ExactWorkspace workspace)
    {
        var denominators = _denominatorOf ??= FindDenominators(_fractions!);
        var count = 0;
        for (var j = 0; j < row.Length; j++)
        {
            var (term, denominator) = _fractions![j];
            term.Multiply(row[j]);
            workspace.Add(term, denominator, denominators[j], ref count);
        }

        return SumTerms(workspace, count);
    }

    // Two terms with different denominators need a common one, and long denominators make that slow. Add the terms of
    // each denominator first, so that only the totals need it. The sum is exact, so the order cannot change it.
    private static (ExactProductSum Sum, BigInteger Divisor) SumTerms(ExactWorkspace workspace, int count)
    {
        var (terms, keys) = (workspace.Terms, workspace.Keys);
        Array.Sort(keys, terms, 0, count);
        var totals = 0;
        for (var start = 0; start < count;)
        {
            var end = start + 1;
            while (end < count && keys[end].Denominator == keys[start].Denominator)
            {
                end++;
            }

            var total = AddPairs(terms.AsSpan(start, end - start));
            start = end;
            if (total.Sum.Sign != 0)
            {
                terms[totals] = total;
                keys[totals++] = (0, total.Sum.MagnitudeExponent - (int)total.Divisor.GetBitLength());
            }
        }

        Array.Sort(keys, terms, 0, totals);
        return totals == 0 ? (default, BigInteger.One) : AddPairs(terms.AsSpan(0, totals));
    }

    // Adding one term after another would shift and copy a long sum for every term if the exponents lie far apart. The
    // terms are in order of size, so add neighbors in pairs instead. Terms far apart then meet only in the last steps.
    private static (ExactProductSum Sum, BigInteger Divisor) AddPairs(Span<(ExactProductSum Sum, BigInteger Divisor)> terms)
    {
        for (var count = terms.Length; count > 1; count = (count + 1) / 2)
        {
            for (var i = 0; i < count; i += 2)
            {
                var (sum, divisor) = terms[i];
                if (i + 1 < count)
                {
                    var (other, otherDivisor) = terms[i + 1];
                    sum.AddQuotient(other, ExactProductSum.FromFixedPoint(otherDivisor, 0), ref divisor);
                }

                terms[i / 2] = (sum, divisor);
            }
        }

        return terms[0];
    }

    // Number the distinct odd parts of the denominators.
    private static int[] FindDenominators((ExactProductSum Numerator, ExactProductSum Denominator)[] fractions)
    {
        var numbers = new int[fractions.Length];
        var known = new Dictionary<BigInteger, int>();
        var previous = BigInteger.Zero;
        for (var j = 0; j < fractions.Length; j++)
        {
            // Neighbors often share the digits of one denominator. Comparing those takes no time, but hashing does.
            var odd = fractions[j].Denominator.GetOddPart().Odd;
            if (odd == previous)
            {
                numbers[j] = numbers[j - 1];
            }
            else if (!known.TryGetValue(odd, out numbers[j]))
            {
                numbers[j] = known.Count;
                known.Add(odd, numbers[j]);
            }

            previous = odd;
        }

        return numbers;
    }

    // One call to Predict makes at most one of these, on the first row that needs it.
    private sealed class ExactWorkspace(int width)
    {
        internal (ExactProductSum Sum, BigInteger Divisor)[] Terms { get; } = new (ExactProductSum, BigInteger)[width];
        internal (int Denominator, int Size)[] Keys { get; } = new (int, int)[width];

        internal void Add(in ExactProductSum term, in ExactProductSum denominator, int key, ref int count)
        {
            if (term.Sign != 0)
            {
                var (sum, divisor) = (new ExactProductSum(), BigInteger.One);
                sum.AddQuotient(term, denominator, ref divisor);
                Terms[count] = (sum, divisor);
                Keys[count++] = (key, sum.MagnitudeExponent);
            }
        }
    }

    // Concurrent queries share each solve. Only a solve that has not finished keeps the statistics.
    private sealed class DeferredSolve
    {
        private readonly Lazy<RidgeCoefficients> _solution;
        private volatile RidgeStatistics? _pending;

        internal DeferredSolve(RidgeStatistics statistics, bool requireExact)
        {
            _pending = statistics;

            // Lazy releases this factory once the result is available.
            _solution = new(() => Solve(statistics, requireExact));
        }

        // Null means that Value returns at once.
        internal RidgeStatistics? Pending => _pending;

        internal RidgeCoefficients Value
        {
            get
            {
                var solution = _solution.Value;
                if (_pending is not null)
                {
                    _pending = null;
                }

                return solution;
            }
        }

        private static RidgeCoefficients Solve(RidgeStatistics statistics, bool requireExact)
        {
            try
            {
                return RidgeRefinement.RefineAll(statistics, CancellationToken.None, requireExact);
            }
            catch (Exception ex) when (statistics.IsRestored &&
                (ex is ArgumentException or InvalidOperationException or DivideByZeroException))
            {
                // Only this solve can show that saved sums do not form a positive definite system.
                throw SavedFileError.Load(SavedFileError.InvalidValue, "The sums of the ridge step do not fit together.");
            }
        }
    }
}
