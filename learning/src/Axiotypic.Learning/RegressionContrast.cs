// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.Learning;

internal static class RegressionContrast
{
    // A zero or subnormal reported slope can hide a representable effect on a row.
    // Keep the same scaled weights or fractions as the predictor until after multiplication.
    internal static (double Center, double Remainder) SmallSlopeEffect(IRegressionModel model, int column,
        double value, double center, double remainder)
    {
        if (value == center && remainder == 0)
        {
            return default;
        }

        var (slope, divisor) = model switch
        {
            OrdinaryLeastSquaresRegressionModel fit =>
                (fit.Predictor.ExactSlope(column), ExactProductSum.FromFixedPoint(1, 0)),
            RidgeRegressionModel { Coefficients: { } coefficients } => coefficients.SmallSlope(column),
            _ => default,
        };
        if (slope.Sign == 0)
        {
            return default;
        }

        var difference = ExactProductSum.Difference(value, center);
        difference.AddProduct(-remainder, 1);
        difference.Multiply(slope);
        // The rounded products of two columns can cancel while their errors still contribute to the group.
        var effect = difference.GetSum(divisor);
        var rounded = divisor;
        rounded.Multiply(-effect);
        difference.Add(rounded);
        return (effect, difference.GetSum(divisor));
    }
}
