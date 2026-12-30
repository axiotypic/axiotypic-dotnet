// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Modeling;

/// <summary>Specifies the divisor applied after centering. The default leaves the units unchanged.</summary>
/// <remarks>
/// Each encoded value is (value − center) / divisor. For example, a divisor of 10 expresses an age
/// in years in units of decades. A one-unit change in the encoded column then represents ten years.
/// </remarks>
public readonly record struct Scale
{
    private Scale(double divisor, bool learn) => (Value, Learn) = (divisor, learn);
    internal double Value { get; }

    /// <summary>Gets the fixed divisor, which is 1 for the default. It has no meaning if the divisor is learned.</summary>
    internal double Divisor => Value == 0 ? 1 : Value;

    internal bool Learn { get; }

    /// <summary>Divide by the training sample standard deviation.</summary>
    /// <remarks>
    /// For n observations, sum the squared differences from the sample mean, divide by n − 1
    /// and take the square root. This requires complete data, at least two observations and a
    /// positive, finite result. Request <see cref="Center.Mean"/> separately to subtract the mean.
    /// </remarks>
    public static Scale SampleStandardDeviation => new(0, true);

    /// <summary>Divide by a fixed finite positive value.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The divisor is zero, negative or nonfinite.</exception>
    public static Scale By(double divisor) => double.IsFinite(divisor) && divisor > 0
        ? new(divisor, false) : throw new ArgumentOutOfRangeException(nameof(divisor));
}
