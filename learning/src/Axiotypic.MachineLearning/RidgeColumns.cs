// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;
using Axiotypic.Numerics;

namespace Axiotypic.MachineLearning;

// A proportional group has columns (rⱼ/r)x, where x is the representative
// and rⱼ and r are entries from the same nonzero row, less their common factor. For total slope w on x,
// the minimum-norm slopes are w r rⱼ/Q with Q = Σrⱼ². Their penalty is λw²r²/Q.
internal sealed class RidgeColumns
{
    private readonly int[] _groups;
    private readonly double[]? _references;
    private readonly ExactProductSum[]? _groupNorms;
    private readonly double[]? _constants;

    internal RidgeColumns(in ReadOnlyTensorSpan<double> features, bool penalizeIntercept,
        CancellationToken cancellationToken)
    {
        var width = (int)features.Lengths[1];
        _groups = new int[width];
        var representatives = new int[width];
        var firstNonzeroRows = new int[width];
        for (var j = 0; j < width; j++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var first = features[0, j];
            var i = 1;
            while (i < features.Lengths[0] && features[i, j] == first)
            {
                cancellationToken.ThrowIfCancellationRequested();
                i++;
            }

            if (i == features.Lengths[0])
            {
                _groups[j] = -1;
                if (penalizeIntercept)
                {
                    _constants ??= new double[width];
                    _constants[j] = first;
                }

                continue;
            }

            // Proportional columns have the same first nonzero row, which rules out most pairs at once.
            // Choose the largest representative so Q/r² stays between one and the group size.
            var referenceRow = first == 0 ? i : 0;
            var right = features[referenceRow, j];
            var group = 0;
            while (group < Count)
            {
                var representative = representatives[group];
                var left = features[referenceRow, representative];
                if (firstNonzeroRows[group] == referenceRow
                    && Proportional(features, representative, j, left, right, cancellationToken))
                {
                    _references ??= new double[width];
                    _references[representative] = left;
                    _references[j] = right;
                    if (Math.Abs(right) > Math.Abs(left))
                    {
                        representatives[group] = j;
                    }

                    break;
                }

                group++;
            }

            if (group == Count)
            {
                firstNonzeroRows[Count] = referenceRow;
                representatives[Count++] = j;
            }

            _groups[j] = group;
        }

        Representatives = Count == width ? null : representatives[..Count];
        if (_references is not null)
        {
            ReduceReferences();
            _groupNorms = SumGroupNorms();
        }

        ConstantNormSquared = SumConstantNorm();
        if (_constants is not null)
        {
            // For c = (1, constant features), D = cᵀc, a constant effect b gives
            // coefficients cb/D. Fit b/s for a power of two s ≥ D/max|c| where
            // possible, since b can overflow even when its coefficients fit.
            var (value, exponent) = ConstantNormSquared.GetNormalizedSum();
            var largest = Math.Max(1, Math.Abs(TensorPrimitives.MaxMagnitude<double>(_constants)));
            InterceptShift = Math.Min(1023, exponent + 1 - Math.ILogB(largest));
            InterceptNorm = Math.Sqrt(Math.ScaleB(value, exponent - 2 * InterceptShift));
        }
    }

    // Restores saved columns for a later solve. That needs no intercept shift, which only scales the first fit.
    internal RidgeColumns(int[] groups, int count, int[]? representatives, double[]? references, double[]? constants)
    {
        _groups = groups;
        Count = count;
        Representatives = representatives;
        _references = references;
        _constants = constants;
        _groupNorms = references is null ? null : SumGroupNorms();
        ConstantNormSquared = SumConstantNorm();
    }

    internal int FeatureCount => _groups.Length;
    internal int Count { get; }
    internal int[]? Representatives { get; }
    internal ExactProductSum ConstantNormSquared { get; }
    internal int InterceptShift { get; }
    internal double InterceptNorm { get; } = 1;
    internal ReadOnlySpan<int> Groups => _groups;
    internal double[]? References => _references;
    internal double[]? Constants => _constants;
    internal int Representative(int group) => Representatives?[group] ?? group;
    internal int Group(int original) => _groups[original];
    internal double Constant(int original) => _constants?[original] ?? 0;

    // Every formula uses ratios of the references in one group. Divide each group by its largest
    // common divisor, so that a fitted model keeps these ratios and not entries of a training row.
    private void ReduceReferences()
    {
        var divisors = new long[Count];
        var lowest = new int[Count];
        for (var j = 0; j < FeatureCount; j++)
        {
            if (_references![j] != 0)
            {
                var (odd, exponent) = OddPart(_references[j]);
                var group = _groups[j];
                lowest[group] = divisors[group] == 0 ? exponent : Math.Min(lowest[group], exponent);
                divisors[group] = (long)BigInteger.GreatestCommonDivisor(divisors[group], odd);
            }
        }

        for (var group = 0; group < Count; group++)
        {
            if (divisors[group] != 0)
            {
                // Make every reference an integer, unless that would overflow the largest one.
                var room = 1023 - Math.ILogB(_references![Representative(group)]);
                lowest[group] = Math.Max(lowest[group], -room);
            }
        }

        for (var j = 0; j < FeatureCount; j++)
        {
            if (_references![j] != 0)
            {
                var (odd, exponent) = OddPart(_references[j]);
                var group = _groups[j];
                _references[j] = Math.ScaleB(odd / divisors[group], exponent - lowest[group]);
            }
        }

        static (long Odd, int Exponent) OddPart(double value)
        {
            var significand = ExactProductSum.Significand(value, out var exponent);
            var shift = BitOperations.TrailingZeroCount(significand);
            return (significand >> shift, exponent + shift);
        }
    }

    private ExactProductSum[] SumGroupNorms()
    {
        var norms = new ExactProductSum[Count];
        for (var j = 0; j < FeatureCount; j++)
        {
            if (_references![j] != 0)
            {
                norms[_groups[j]].AddProduct(_references[j], _references[j]);
            }
        }

        return norms;
    }

    private ExactProductSum SumConstantNorm()
    {
        var sum = new ExactProductSum();
        sum.AddProduct(1, 1);
        foreach (var constant in _constants ?? [])
        {
            sum.AddProduct(constant, constant);
        }

        return sum;
    }

    // Only groups with multiple columns store a nonzero reference. Singletons
    // use r = Q = 1, leaving their penalty and coefficient unchanged.
    private bool HasCopies(int group) => _references is not null && _references[Representative(group)] != 0;

    internal ExactProductSum GroupNormSquared(int group)
        => HasCopies(group) ? _groupNorms![group] : ExactProductSum.FromFixedPoint(1, 0);

    internal ExactProductSum RepresentativeSquared(int group)
    {
        if (!HasCopies(group))
        {
            return ExactProductSum.FromFixedPoint(1, 0);
        }

        var r = _references![Representative(group)];
        var square = new ExactProductSum();
        square.AddProduct(r, r);
        return square;
    }

    internal double RelativeNorm(int group)
        => HasCopies(group) ? Math.Sqrt(GroupNormSquared(group).GetSum(RepresentativeSquared(group))) : 1;

    // The input fraction represents w/Q. Keep both factors separate because
    // the product and the ratio of reference values can each exceed double range.
    internal void ExpandSlope(int original, ref ExactProductSum numerator)
    {
        if (_references is not null && _references[original] != 0)
        {
            numerator.Multiply(_references[Representative(Group(original))]);
            numerator.Multiply(_references[original]);
        }
    }

    internal static void CopyRow(in ReadOnlyTensorSpan<double> features, int row, int[]? representatives,
        Span<double> destination)
    {
        if (representatives is null)
        {
            DenseData.CopyRow(features, row, destination);
            return;
        }

        for (var j = 0; j < representatives.Length; j++)
        {
            destination[j] = features[row, representatives[j]];
        }
    }

    private static bool Proportional(in ReadOnlyTensorSpan<double> features, int left, int right,
        double leftReference, double rightReference, CancellationToken cancellationToken)
    {
        for (var i = 0; i < features.Lengths[0]; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!SameRatio(features[i, left], features[i, right], leftReference, rightReference))
            {
                return false;
            }
        }

        return true;
    }

    private static bool SameRatio(double x, double y, double x0, double y0)
    {
        if ((x == x0 && y == y0) || (x == 0 && y == 0))
        {
            return true;
        }

        if (Math.Abs(x0) == Math.Abs(y0))
        {
            return x0 == y0 ? x == y : x == -y;
        }

        // Unequal rounded products rule out a match. Equal products can
        // hide a difference even without overflow or underflow.
        if (x * y0 != y * x0)
        {
            return false;
        }

        var difference = new ExactProductSum();
        difference.AddProduct(x, y0);
        difference.AddProduct(-y, x0);
        return difference.MagnitudeExponent == int.MinValue;
    }
}
