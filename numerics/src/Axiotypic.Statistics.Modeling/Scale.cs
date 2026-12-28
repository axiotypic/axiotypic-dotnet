// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Modeling;

/// <summary>Specifies the divisor applied after centering. The default leaves the units unchanged.</summary>
public readonly record struct Scale
{
    private Scale(double divisor, bool learn) => (Value, Learn) = (divisor, learn);
    internal double Value { get; }

    /// <summary>Gets the fixed divisor, which is 1 for the default. It has no meaning if the divisor is learned.</summary>
    internal double Divisor => Value == 0 ? 1 : Value;

    internal bool Learn { get; }

    /// <summary>Divide by the training sample standard deviation.</summary>
    public static Scale SampleStandardDeviation => new(0, true);

    /// <summary>Divide by a fixed finite positive value.</summary>
    public static Scale By(double divisor) => double.IsFinite(divisor) && divisor > 0
        ? new(divisor, false) : throw new ArgumentOutOfRangeException(nameof(divisor));
}
