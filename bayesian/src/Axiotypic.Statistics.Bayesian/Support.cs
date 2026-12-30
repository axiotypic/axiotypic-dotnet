// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

/// <summary>The values that a continuous distribution can give.</summary>
internal readonly record struct Support(ParameterTransform Transform, Interval? Bounds = null)
{
    internal static Support Real => new(ParameterTransform.Identity);
    internal static Support Positive => new(ParameterTransform.Log);
    internal static Support Unit => new(ParameterTransform.Logit);

    // The endpoints of a bounded prior have zero probability, even if rounding can produce one.
    internal bool IsPositive => Transform is ParameterTransform.Log or ParameterTransform.Logit || Bounds is { Lower: >= 0 };

    internal double? LowerBound => Transform == ParameterTransform.UpperLog ? null : Bounds?.Lower;
    internal double? UpperBound => Transform == ParameterTransform.LowerLog ? null : Bounds?.Upper;

    internal Expr Values(Expr coordinates) => Transform switch
    {
        ParameterTransform.Identity => coordinates,
        ParameterTransform.Log => Functions.Exp(coordinates),
        ParameterTransform.Logit => Functions.Logistic(coordinates),
        ParameterTransform.LowerLog => Bounds!.Value.Lower + Functions.Exp(coordinates),
        ParameterTransform.UpperLog => Bounds!.Value.Upper - Functions.Exp(-coordinates),
        ParameterTransform.ScaledLogit => new Expr(Operation.ScaledLogistic, coordinates.Length, coordinates,
            data: [Bounds!.Value.Lower, Bounds.Value.Upper], dimension: coordinates.GroupDimension),
        _ => throw new InvalidOperationException("Unknown support."),
    };
}

/// <summary>A fixed interval for the scaled logit, shared by the graph and the projection of draws.</summary>
internal readonly record struct Interval(double Lower, double Upper)
{
    internal static Interval Create(double lower, double upper)
    {
        if (!double.IsFinite(lower))
        {
            throw new ArgumentOutOfRangeException(nameof(lower));
        }

        if (!double.IsFinite(upper) || upper <= lower)
        {
            throw new ArgumentOutOfRangeException(nameof(upper), "Supply a finite upper bound greater than the lower bound.");
        }

        return new Interval(lower, upper);
    }

    internal Support Support => this is { Lower: 0, Upper: 1 }
        ? Support.Unit : new Support(ParameterTransform.ScaledLogit, this);

    // The distance between two finite endpoints can overflow. Halving first is safe only in that case.
    private double HalfWidth => (0.5 * Upper) - (0.5 * Lower);

    internal double LogWidth => double.IsFinite(Upper - Lower)
        ? Math.Log(Upper - Lower) : Math.Log(HalfWidth) + Math.Log(2);

    internal double FromCoordinate(double z)
    {
        if (z == 0)
        {
            var sum = Lower + Upper;
            return double.IsFinite(sum) ? sum / 2 : (Lower / 2) + (Upper / 2);
        }

        // Measure from the nearer endpoint so the small tail survives even when the other rounds to one.
        var (scale, fraction, _) = Tail(z);
        return z > 0 ? Math.FusedMultiplyAdd(-scale, fraction, Upper) : Math.FusedMultiplyAdd(scale, fraction, Lower);
    }

    internal double Derivative(double z)
    {
        var (scale, fraction, complement) = Tail(z);
        return scale * fraction * complement;
    }

    // With r = exp(−|z|/2), the distance from the nearer bound is width × r × r/(1 + r²).
    // Multiply by the width before squaring, since r² can underflow even when the distance is appreciable.
    private (double Scale, double Fraction, double Complement) Tail(double z)
    {
        var r = Math.Exp(-0.5 * Math.Abs(z));
        var denominator = 1 + (r * r);
        var width = Upper - Lower;
        return double.IsFinite(width)
            ? (width * r, r / denominator, 1 / denominator)
            : (HalfWidth * r, 2 * r / denominator, 1 / denominator);
    }
}
