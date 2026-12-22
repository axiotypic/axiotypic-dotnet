// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Values.Units;

/// <summary>Named definitions from <see cref="UnitCatalogue.Default"/>.</summary>
public static class KnownUnits
{
    /// <summary>One second (s).</summary>
    public static UnitDefinition Second { get; } = new(QuantityKind.Duration, "s", 1, ConversionKind.Linear);

    /// <summary>One minute (min), equal to 60 seconds.</summary>
    public static UnitDefinition Minute { get; } = new(QuantityKind.Duration, "min", 60, ConversionKind.Linear);

    /// <summary>One hour (h), equal to 3,600 seconds.</summary>
    public static UnitDefinition Hour { get; } = new(QuantityKind.Duration, "h", 3600, ConversionKind.Linear);

    /// <summary>One millimetre (mm).</summary>
    public static UnitDefinition Millimetre { get; } = new(QuantityKind.Length, "mm", 1, ConversionKind.Linear);

    /// <summary>One centimetre (cm).</summary>
    public static UnitDefinition Centimetre { get; } = new(QuantityKind.Length, "cm", 10, ConversionKind.Linear);

    /// <summary>One metre (m).</summary>
    public static UnitDefinition Metre { get; } = new(QuantityKind.Length, "m", 1000, ConversionKind.Linear);

    /// <summary>One kilometre (km).</summary>
    public static UnitDefinition Kilometre { get; } = new(QuantityKind.Length, "km", 1_000_000, ConversionKind.Linear);

    /// <summary>One gram (g).</summary>
    public static UnitDefinition Gram { get; } = new(QuantityKind.Mass, "g", 1, ConversionKind.Linear);

    /// <summary>One kilogram (kg).</summary>
    public static UnitDefinition Kilogram { get; } = new(QuantityKind.Mass, "kg", 1000, ConversionKind.Linear);

    /// <summary>One counted item (1).</summary>
    public static UnitDefinition One { get; } = new(QuantityKind.Count, "1", 1, ConversionKind.IdentityOnly);

    /// <summary>A ratio expressed as a fraction of one (1).</summary>
    public static UnitDefinition Fraction { get; } = new(QuantityKind.Fraction, "1", 100, ConversionKind.Linear);

    /// <summary>One percent (%), equal to one hundredth.</summary>
    public static UnitDefinition Percent { get; } = new(QuantityKind.Fraction, "%", 1, ConversionKind.Linear);

    /// <summary>A reading in degrees Celsius (Cel). Only same-unit storage is supported.</summary>
    public static UnitDefinition Celsius { get; } = new(QuantityKind.Temperature, "Cel", 1, ConversionKind.IdentityOnly, "°C");
}
