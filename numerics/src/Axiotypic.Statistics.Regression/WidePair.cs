// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Regression;

/// <summary>A number with about 32 digits and an exponent of its own, so that no product or quotient leaves its range.</summary>
/// <param name="Value">The digits. The first number is in [1, 2) or (-2, -1], or zero.</param>
/// <param name="Exponent">The power of two that multiplies them.</param>
internal readonly record struct WidePair(DoublePair Value, int Exponent)
{
    internal bool IsZero => Value.High == 0;

    internal static WidePair From(DoublePair value, int exponent = 0)
    {
        if (value.High == 0)
        {
            return default;
        }

        var shift = Math.ILogB(value.High);
        return new(value.Scale(-shift), exponent + shift);
    }

    internal static WidePair From(double value) => From(new DoublePair(value));

    /// <summary>Gets the square root of a positive double.</summary>
    internal static WidePair Sqrt(double value)
    {
        var half = Math.ILogB(value) >> 1;
        return From(DoublePair.Sqrt(new DoublePair(Math.ScaleB(value, -2 * half))), half);
    }

    /// <summary>Gets the number with the larger power of two.</summary>
    internal WidePair GetLarger(WidePair other) => IsZero || (!other.IsZero && other.Exponent > Exponent) ? other : this;

    /// <summary>Compares the sizes of two numbers, rounded to doubles.</summary>
    internal int CompareMagnitude(WidePair other) => IsZero || other.IsZero ? other.IsZero.CompareTo(IsZero)
        : (Exponent, Math.Abs(Value.High)).CompareTo((other.Exponent, Math.Abs(other.Value.High)));

    public static WidePair operator +(WidePair a, WidePair b)
    {
        if (a.IsZero || b.IsZero)
        {
            return a.IsZero ? b : a;
        }

        // A number that is too small for the common exponent is also too small to change the sum.
        var exponent = Math.Max(a.Exponent, b.Exponent);
        return From(a.Value.Scale(a.Exponent - exponent) + b.Value.Scale(b.Exponent - exponent), exponent);
    }

    public static WidePair operator -(WidePair a, WidePair b) =>
        a + b with { Value = new DoublePair(-b.Value.High, -b.Value.Low) };

    public static WidePair operator *(WidePair a, WidePair b) => From(a.Value * b.Value, a.Exponent + b.Exponent);

    /// <summary>Divides by a number that is not zero.</summary>
    public static WidePair operator /(WidePair a, WidePair b) => From(a.Value / b.Value, a.Exponent - b.Exponent);

    /// <summary>Rounds to a double, which can be zero or infinite.</summary>
    internal double Restore() => Math.ScaleB(Value.High, Exponent);
}
