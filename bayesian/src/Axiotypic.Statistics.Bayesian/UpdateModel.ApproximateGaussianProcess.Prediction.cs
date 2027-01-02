// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Runtime.CompilerServices;

namespace Axiotypic.Statistics.Bayesian;

public sealed partial class UpdateModel
{
    /// <summary>Rebuilds an approximate curve from the current joint draw, at the inputs of new observations.</summary>
    /// <param name="name">The name that declared the curve. The source draws must hold name.coefficients.</param>
    /// <param name="inputs">One input per new row, inside the interval of the curve. The fit need not have used them.</param>
    /// <remarks>
    /// The curve stays the one that was fitted. New observations change the weights of the draws and add no freedom to the
    /// curve. To use the curve again after this update, retain its coefficients with <see cref="RetainAll"/> or
    /// <c>Retain(name + ".coefficients")</c>. The curve refuses <see cref="ApproximateGaussianProcess.StraightLine"/> and
    /// <see cref="ApproximateGaussianProcess.Average"/>, which belong to the inputs of the fit.
    /// </remarks>
    /// <exception cref="ArgumentException">The source draws do not hold the curve, or there are no inputs.</exception>
    /// <exception cref="ArgumentOutOfRangeException">An input is not a number or lies outside the interval, or there are too
    /// many distinct inputs for one array of basis functions.</exception>
    public ApproximateGaussianProcess FittedCurve(string name, ReadOnlySpan<double> inputs)
    {
        var variable = _source.CurveCoefficients(name);
        var basis = variable.Dimension!.Basis!;
        var points = new CurvePoints(basis, inputs);
        return new ApproximateGaussianProcess(basis, Fitted(variable.Name), points, isRebuilt: true);
    }

    /// <summary>Rebuilds an approximate curve at inputs of any number type, after converting them to doubles.</summary>
    /// <inheritdoc cref="FittedCurve(string, ReadOnlySpan{double})"/>
    [OverloadResolutionPriority(-1)]
    public ApproximateGaussianProcess FittedCurve<T>(string name, ReadOnlySpan<T> inputs) where T : struct, INumberBase<T> =>
        FittedCurve(name, NumericValues.ToDoubles(inputs, nameof(inputs)));
}
