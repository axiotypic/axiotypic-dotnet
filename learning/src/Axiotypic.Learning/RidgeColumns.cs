// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics;

namespace Axiotypic.Learning;

// A proportional group has columns (rⱼ/r)x, where x is the representative
// and rⱼ and r are entries from the same nonzero row. For total slope w on x,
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
        var normSquared = new ExactProductSum();
        normSquared.AddProduct(1, 1);
        var largest = 1.0;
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
                    normSquared.AddProduct(first, first);
                    largest = Math.Max(largest, Math.Abs(first));
                }

                continue;
            }

            // Proportional columns have the same first nonzero row. Choose the
            // largest representative so Q/r² stays between one and the group size.
            var referenceRow = first == 0 ? i : 0;
            var right = features[referenceRow, j];
            var group = 0;
            while (group < Count)
            {
                var representative = representatives[group];
                var left = features[referenceRow, representative];
                if (left != 0 && Proportional(features, representative, j, left, right, cancellationToken))
                {
                    _references ??= new double[width];
                    _groupNorms ??= new ExactProductSum[width];
                    if (_references[representative] == 0)
                    {
                        _references[representative] = left;
                        _groupNorms[group].AddProduct(left, left);
                    }

                    _references[j] = right;
                    _groupNorms[group].AddProduct(right, right);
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
                representatives[Count++] = j;
            }

            _groups[j] = group;
        }

        Representatives = Count == width ? null : representatives[..Count];
        ConstantNormSquared = normSquared;
        if (_constants is not null)
        {
            // For c = (1, constant features), D = cᵀc, a constant effect b gives
            // coefficients cb/D. Fit b/s for a power of two s ≥ D/max|c| where
            // possible, since b can overflow even when its coefficients fit.
            var (value, exponent) = normSquared.GetNormalizedSum();
            InterceptShift = Math.Min(1023, exponent + 1 - Math.ILogB(largest));
            InterceptNorm = Math.Sqrt(Math.ScaleB(value, exponent - 2 * InterceptShift));
        }
    }

    internal int FeatureCount => _groups.Length;
    internal int Count { get; }
    internal int[]? Representatives { get; }
    internal ExactProductSum ConstantNormSquared { get; }
    internal int InterceptShift { get; }
    internal double InterceptNorm { get; } = 1;
    internal int Representative(int group) => Representatives?[group] ?? group;
    internal int Group(int original) => _groups[original];
    internal double Constant(int original) => _constants?[original] ?? 0;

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
