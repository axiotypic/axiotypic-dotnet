// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Modeling;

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
/// <remarks>
/// A category with no chosen coding uses its first level as the reference. A design with no intercept needs a chosen
/// coding for each category, unless one category uses <see cref="Indicators"/>.
/// </remarks>
public sealed class Coding
{
    private Coding(CodingKind kind, object? reference = null) => (Kind, Reference) = (kind, reference);
    internal CodingKind Kind { get; }
    internal object? Reference { get; }
    internal static Coding Default { get; } = new(CodingKind.Treatment);
    internal bool IsDefault => ReferenceEquals(this, Default);

    /// <summary>Use a specified level as the reference.</summary>
    public static Coding Treatment<T>(T reference) where T : notnull =>
        new(CodingKind.Treatment, reference ?? throw new ArgumentNullException(nameof(reference)));

    /// <summary>Constrain the level effects to sum to zero.</summary>
    public static Coding Sum() => new(CodingKind.Sum);

    /// <summary>Include every level as an indicator.</summary>
    public static Coding Indicators() => new(CodingKind.Indicators);

    // The builder and the formulas share this rule. Without an intercept, the default coding would hold the first level
    // at zero, which few callers expect. It returns the text of the error, or null if the design is valid.
    // The interactions are read only for an error, so a valid design does not scan them.
    internal static string? FindMissingChoice(bool intercept,
        IReadOnlyCollection<(string Name, bool UsesIndicators, bool UsesDefaultCoding)> inputs,
        IEnumerable<(string Left, string Right)> interactions, bool varyingIntercept = false)
    {
        if (intercept || inputs.Any(input => input.UsesIndicators))
        {
            return null;
        }

        var missing = inputs.Where(input => input.UsesDefaultCoding).Select(input => input.Name).ToArray();
        if (missing.Length == 0)
        {
            return null;
        }

        var names = List(missing, "and");
        var one = missing.Length == 1;

        // Full indicators are not valid in an interaction, and only one category can use them.
        var interacting = interactions.SelectMany(pair => new[] { pair.Left, pair.Right }).ToHashSet(StringComparer.Ordinal);
        var alone = missing.Where(name => !interacting.Contains(name)).ToArray();
        var indicators = alone.Length == 0 ? "Or choose a"
            : $"Or use Coding.Indicators() for {List(alone, "or")} to give each of its levels a column. Or choose another";

        // An intercept that varies by group has a mean of zero, so it does not replace this one. The caller can see it.
        var outside = varyingIntercept ? " outside Varying" : "";
        return $"The model has no intercept{outside}, and no coding was chosen for the {(one ? "category" : "categories")} {names}. " +
            $"Add Intercept{outside}. {indicators} coding for {(one ? "" : "each of ")}{names}: Coding.Treatment(reference), which " +
            "holds the reference level at zero, or Coding.Sum(), which makes the level effects add to zero.";

        static string List(IEnumerable<string> names, string conjunction)
        {
            var quoted = names.Select(name => $"'{name}'").ToArray();
            return quoted.Length == 1 ? quoted[0]
                : $"{string.Join(", ", quoted[..^1])} {conjunction} {quoted[^1]}";
        }
    }
}
