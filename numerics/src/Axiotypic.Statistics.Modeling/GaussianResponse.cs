// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Modeling;

/// <summary>Real-valued Gaussian observations for the identity link.</summary>
/// <remarks>
/// The model treats each measurement as a mean plus normally distributed error. The identity
/// link puts the mean, predictor and any fixed offset in the same units as the observation.
/// </remarks>
public sealed class GaussianResponse : Response
{
    private readonly double[] _values;

    internal GaussianResponse(string name, double[] values, string parameter) : base(Family.Gaussian, values.Length, name)
    {
        ArgumentOutOfRangeException.ThrowIfZero(values.Length, parameter);
        _values = values;
    }

    /// <summary>Gets the observations in their original order.</summary>
    public ReadOnlySpan<double> Values => _values;
}
