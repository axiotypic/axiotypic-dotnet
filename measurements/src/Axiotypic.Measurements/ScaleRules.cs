// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Measurements;

/// <summary>Capabilities of individual values. Aggregation also depends on the protocol.</summary>
public static class ScaleRules
{
    /// <summary>Whether ranking is meaningful.</summary>
    public static bool SupportsOrder(MeasurementScale scale) => CanAnalyzeAs(scale, MeasurementScale.Ordinal);

    /// <summary>Whether differences are meaningful.</summary>
    public static bool SupportsDifferences(MeasurementScale scale) => CanAnalyzeAs(scale, MeasurementScale.Interval);

    /// <summary>Whether ratios with a nonzero denominator are meaningful.</summary>
    public static bool SupportsRatios(MeasurementScale scale) => CanAnalyzeAs(scale, MeasurementScale.Ratio);

    /// <summary>Whether the unit and origin are both fixed.</summary>
    public static bool HasFixedReference(MeasurementScale scale) => CanAnalyzeAs(scale, MeasurementScale.Absolute);

    /// <summary>Whether the requested interpretation follows from the declared scale.</summary>
    public static bool CanAnalyzeAs(MeasurementScale declared, MeasurementScale requested)
    {
        Validate(declared, nameof(declared));
        return requested switch
        {
            MeasurementScale.Nominal => true,
            MeasurementScale.Ordinal => declared is not MeasurementScale.Nominal,
            MeasurementScale.Interval => declared is MeasurementScale.Interval or MeasurementScale.Ratio or MeasurementScale.Absolute,
            MeasurementScale.Ratio => declared is MeasurementScale.Ratio or MeasurementScale.Absolute,
            MeasurementScale.Absolute => declared is MeasurementScale.Absolute,
            _ => throw new ArgumentOutOfRangeException(nameof(requested)),
        };
    }

    internal static void Validate(MeasurementScale scale, string paramName = "scale")
    {
        if (scale == MeasurementScale.Unspecified || !Enum.IsDefined(scale))
        {
            throw new ArgumentOutOfRangeException(paramName, scale, "A defined measurement scale is required.");
        }
    }
}
