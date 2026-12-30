// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Modeling;

/// <summary>Specifies what to subtract before scaling a continuous predictor.</summary>
/// <remarks>
/// The default subtracts zero. For an age predictor, centering at 10 makes the encoded value
/// zero at age 10. With an intercept, the intercept then refers to age 10 when the other columns
/// and offset are zero.
/// </remarks>
public readonly record struct Center
{
    private Center(double value, bool learn) => (Value, Learn) = (value, learn);
    internal double Value { get; }
    internal bool Learn { get; }

    /// <summary>Subtract the training mean.</summary>
    public static Center Mean => new(0, true);

    /// <summary>Subtract a fixed finite value.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The center is NaN or infinite.</exception>
    public static Center At(double value) => double.IsFinite(value)
        ? new(value, false) : throw new ArgumentOutOfRangeException(nameof(value));
}
