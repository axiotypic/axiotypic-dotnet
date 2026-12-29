// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.Statistics.Modeling;

/// <summary>Chooses the encoding for a categorical predictor.</summary>
/// <remarks>
/// <para>
/// A categorical predictor, or factor, has a finite set of possible values called levels. Coding
/// turns each level into a row of numbers. In a Gaussian model with only an intercept and
/// one factor, treatment coding compares each level mean with a reference mean. Sum coding compares
/// each with the unweighted average of the level means.
/// </para>
/// A category with no chosen coding uses its first level as the reference. A design with no intercept needs a chosen
/// coding for each category, unless one category uses <see cref="Indicators"/>.
/// </remarks>
/// <example>
/// With B as the reference, the two indicator columns represent A and C. The intercept is the
/// only nonzero entry for a row in B.
/// <code language="csharp">
/// using Axiotypic.Statistics.Modeling;
///
/// var design = new DesignMatrixBuilder().Intercept()
///     .Categorical&lt;string&gt;("team", ["A", "B", "C"], ["A", "B", "C"], Coding.Treatment("B"))
///     .Build();
/// var reference = design.RowSpan(1); // [1, 0, 0]
/// </code>
/// </example>
public sealed class Coding
{
    private Coding(CodingKind kind, object? reference = null) => (Kind, Reference) = (kind, reference);
    internal CodingKind Kind { get; }
    internal object? Reference { get; }
    internal static Coding Default { get; } = new(CodingKind.Treatment);
    internal bool IsDefault => ReferenceEquals(this, Default);

    /// <summary>Use a specified level as the reference.</summary>
    /// <remarks>
    /// The reference has zeros in all the factor's columns. Each other level has a one in its
    /// own column. With a logit link and no interactions, exponentiating one of these coefficients
    /// gives the odds ratio for that level relative to the reference, holding other inputs and offsets fixed.
    /// </remarks>
    public static Coding Treatment<T>(T reference) where T : notnull =>
        new(CodingKind.Treatment, reference ?? throw new ArgumentNullException(nameof(reference)));

    /// <summary>Constrain the level effects to sum to zero.</summary>
    /// <remarks>
    /// For three levels A, B and C, the codes are (1, 0), (0, 1) and (−1, −1). If the first two
    /// effects are 2 and 3, the last is −5. The constraint applies to the level effects on the
    /// linear predictor scale, regardless of how many observations each level has.
    /// </remarks>
    public static Coding Sum() => new(CodingKind.Sum);

    /// <summary>Include every level as an indicator.</summary>
    /// <remarks>
    /// Each row has a one for its level and zeros elsewhere. These columns sum to the intercept.
    /// Use this coding for at most one factor, without an intercept or interactions involving that factor.
    /// </remarks>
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
            var quoted = names.Select(name => $"'{MessageText.Describe(name)}'").ToArray();
            return quoted.Length == 1 ? quoted[0]
                : $"{string.Join(", ", quoted[..^1])} {conjunction} {quoted[^1]}";
        }
    }
}
