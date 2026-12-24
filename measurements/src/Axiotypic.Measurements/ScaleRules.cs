// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Measurements;

/// <summary>Capabilities of individual values. Aggregation also depends on the protocol.</summary>
/// <remarks>Every member throws <see cref="ArgumentOutOfRangeException"/> for an unspecified or undefined scale.</remarks>
public static class ScaleRules
{
    /// <summary>Whether ranking is meaningful.</summary>
    public static bool SupportsOrder(MeasurementScale scale) => IsAtLeast(scale, MeasurementScale.Ordinal);

    /// <summary>Whether differences are meaningful.</summary>
    public static bool SupportsDifferences(MeasurementScale scale) => IsAtLeast(scale, MeasurementScale.Interval);

    /// <summary>Whether ratios with a nonzero denominator are meaningful.</summary>
    public static bool SupportsRatios(MeasurementScale scale) => IsAtLeast(scale, MeasurementScale.Ratio);

    /// <summary>Whether the unit and origin are both fixed.</summary>
    public static bool HasFixedReference(MeasurementScale scale) => IsAtLeast(scale, MeasurementScale.Absolute);

    /// <summary>Whether the requested interpretation follows from the declared scale.</summary>
    public static bool CanAnalyzeAs(MeasurementScale declared, MeasurementScale requested)
    {
        Validate(declared, nameof(declared));
        Validate(requested, nameof(requested));
        return declared >= requested;
    }

    internal static void Validate(MeasurementScale scale, string paramName = "scale")
    {
        if (scale == MeasurementScale.Unspecified || !Enum.IsDefined(scale))
        {
            throw new ArgumentOutOfRangeException(paramName, scale, "A defined measurement scale is required.");
        }
    }

    // The scales are numbered from the weakest to the strongest, and each one permits all that a weaker one does.
    private static bool IsAtLeast(MeasurementScale scale, MeasurementScale weakest)
    {
        Validate(scale);
        return scale >= weakest;
    }
}
