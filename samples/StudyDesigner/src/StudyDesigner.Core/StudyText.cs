// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;

namespace StudyDesigner.Core;

/// <summary>Writes numbers and names the same way in tiles, charts and the report.</summary>
internal static class StudyText
{
    /// <summary>US English, with "25%" and a real minus sign. The invariant culture writes "25 %" and a hyphen.</summary>
    public static CultureInfo Culture { get; } = CreateCulture();

    /// <summary>A result with about three digits.</summary>
    public static string Rounded(double value) => Write(value, 3);

    /// <summary>A number that a person entered, as they entered it.</summary>
    public static string Entered(double value) => Write(value, 9);

    /// <summary>Two results with the same number of decimals.</summary>
    public static (string Lower, string Upper) RoundedPair(double lower, double upper)
    {
        var decimals = Decimals(double.MaxMagnitude(lower, upper), 3);
        return (Write(lower), Write(upper));

        string Write(double value) => Round(value, decimals).ToString("N" + decimals.ToString(Culture), Culture);
    }

    public static string Count(int value) => value.ToString("N0", Culture);

    /// <summary>A chance with one decimal. It never rounds to 0% or 100%, which would say that something is certain.</summary>
    public static string Percent(double chance) => chance switch
    {
        > 0 and < 0.0005 => "<0.1%",
        < 1 and >= 0.9995 => ">99.9%",
        _ => chance.ToString("P1", Culture),
    };

    /// <summary>The target as it was entered, such as "80%".</summary>
    public static string Target(StudyInputs inputs) => Entered(inputs.TargetPercent) + "%";

    /// <summary>"50", "50 and 70" or "50, 70 and 90".</summary>
    public static string List(IReadOnlyList<int> values) => values.Count switch
    {
        0 => "",
        1 => Count(values[0]),
        _ => string.Join(", ", values.SkipLast(1).Select(Count)) + " and " + Count(values[^1]),
    };

    public static string Points(double value) => Entered(value) + (value == 1 ? " point" : " points");

    /// <summary>The words that follow a size: "64 per group" or "64 people".</summary>
    public static string SizeUnit(StudyDesign design) => design == StudyDesign.TwoGroups ? "per group" : "people";

    public static string Size(StudyDesign design, int size) => $"{Count(size)} {SizeUnit(design)}";

    /// <summary>The name of the size itself, for an axis or a field.</summary>
    public static string SizeName(StudyDesign design) => design == StudyDesign.TwoGroups ? "People per group" : "People";

    public static string Name(StudyDesign design) => design switch
    {
        StudyDesign.Paired => "The same people twice",
        StudyDesign.OneGroup => "One group",
        StudyDesign.Regression => "From the causal graph",
        _ => "Two independent groups",
    };

    private static string Write(double value, int digits) =>
        Round(value, Decimals(value, digits)).ToString("#,0." + new string('#', 12), Culture);

    // The number of decimals that shows this many digits, counted from the first one that is not zero.
    private static int Decimals(double value, int digits) =>
        value == 0 ? 0 : int.Clamp(digits - 1 - (int)double.Floor(double.Log10(double.Abs(value))), 0, 12);

    private static double Round(double value, int decimals)
    {
        var rounded = double.Round(value, decimals, MidpointRounding.AwayFromZero);

        // Adding zero turns a negative zero into zero, so that it has no minus sign.
        return rounded + 0.0;
    }

    private static CultureInfo CreateCulture()
    {
        var culture = (CultureInfo)CultureInfo.InvariantCulture.Clone();
        culture.NumberFormat.PercentPositivePattern = 1;
        culture.NumberFormat.PercentNegativePattern = 1;
        culture.NumberFormat.NegativeSign = "\u2212";
        return CultureInfo.ReadOnly(culture);
    }
}
