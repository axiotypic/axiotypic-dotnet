// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Modelling;

/// <summary>Specifies what to subtract before scaling a continuous predictor.</summary>
public readonly record struct Center
{
    private Center(double value, bool learn) => (Value, Learn) = (value, learn);
    internal double Value { get; }
    internal bool Learn { get; }

    /// <summary>Subtract the training mean.</summary>
    public static Center Mean => new(0, true);

    /// <summary>Subtract a fixed finite value.</summary>
    public static Center At(double value) => double.IsFinite(value)
        ? new(value, false) : throw new ArgumentOutOfRangeException(nameof(value));
}

/// <summary>Specifies the divisor applied after centering. The default leaves the units unchanged.</summary>
public readonly record struct Scale
{
    private Scale(double divisor, bool learn) => (Value, Learn) = (divisor, learn);
    internal double Value { get; }
    internal bool Learn { get; }

    /// <summary>Divide by the training sample standard deviation.</summary>
    public static Scale SampleStandardDeviation => new(0, true);

    /// <summary>Divide by a fixed finite positive value.</summary>
    public static Scale By(double divisor) => double.IsFinite(divisor) && divisor > 0
        ? new(divisor, false) : throw new ArgumentOutOfRangeException(nameof(divisor));
}

/// <summary>How the levels of a factor determine the columns of its main effect.</summary>
public enum CodingKind
{
    /// <summary>One column per non-reference level.</summary>
    Treatment,
    /// <summary>The last level has value minus one in every column.</summary>
    Sum,
    /// <summary>One column per level, without an intercept.</summary>
    Indicators,
}

/// <summary>Chooses the encoding for a categorical predictor.</summary>
public sealed class Coding
{
    private Coding(CodingKind kind, object? reference = null) => (Kind, Reference) = (kind, reference);
    internal CodingKind Kind { get; }
    internal object? Reference { get; }
    internal static Coding Default { get; } = new(CodingKind.Treatment);

    /// <summary>Use a specified level as the reference.</summary>
    public static Coding Treatment<T>(T reference) where T : notnull =>
        new(CodingKind.Treatment, reference ?? throw new ArgumentNullException(nameof(reference)));

    /// <summary>Constrain the level effects to sum to zero.</summary>
    public static Coding Sum() => new(CodingKind.Sum);

    /// <summary>Include every level as an indicator.</summary>
    public static Coding Indicators() => new(CodingKind.Indicators);
}
