// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;

namespace Axiotypic.MachineLearning.Modeling;

/// <summary>Trims strings and matches them against the training keys for treatment coding.</summary>
public sealed class FittedTreatmentFeature : FittedFeature
{
    internal FittedTreatmentFeature(ColumnRef<string> source, CategoryLookup<string> levels, int referenceIndex,
        string? unknownLevel)
        : base(source) => (Levels, ReferenceLevel, UnknownLevel) = (levels, levels.Keys[referenceIndex], unknownLevel);

    /// <summary>Gets the trimmed keys in fitted order, including the reference and any reserved key.</summary>
    /// <remarks>The reference has a position in this list but no indicator column. For example, keys
    /// A, B, C with reference B produce two indicators in the order A, C.</remarks>
    public CategoryLookup<string> Levels { get; }

    /// <summary>Gets the level that every indicator of this predictor is compared with.</summary>
    /// <remarks>
    /// A row at this level has zero in all the predictor's indicators. With other inputs fixed, the slope of
    /// <c>site[B]</c> is the difference between site B and the reference on the scale where the model is linear,
    /// such as the log odds for logistic regression. This is the key as it appears in <see cref="Levels"/>.
    /// If the keys ignore case, it can differ in case from the reference in the plan. It is never
    /// <see cref="UnknownLevel"/>, which has an indicator of its own.
    /// </remarks>
    public string ReferenceLevel { get; }

    /// <summary>Gets the fallback key for text outside the fitted levels, or null if such text causes an error.</summary>
    /// <remarks>It is the last of <see cref="Levels"/> and never the reference, which is <see cref="ReferenceLevel"/>.
    /// A declared level keeps its own indicator even if no training row has it, so it does not use this key.
    /// New rows must use compatible key comparisons. A null string always causes an error.
    /// A reserved indicator is zero throughout training. Ridge therefore fits a zero slope for it.
    /// With other inputs fixed, text that uses this key gets the same prediction as the reference level.</remarks>
    public string? UnknownLevel { get; }

    internal override double[] Prepare(FrameColumnIndex data, int[]? sourceRows, ReadOnlySpan<double> destination)
    {
        var series = data.Typed((ColumnRef<string>)Source, nameof(data));
        var rules = FrameKeys.Rules(FrameSeries<string>.Categories(series, nameof(data)), nameof(data));
        if (Membership(rules) != Membership(Levels.Comparers))
        {
            throw new ArgumentException($"The comparer for '{Source.Name}' differs from training.", nameof(data));
        }

        var values = FrameSeries<string>.Values(series, nameof(data));
        var codes = new double[values.Length];
        for (var row = 0; row < values.Length; row++)
        {
            var key = values[row]?.Trim() ?? throw TreatmentFeature.Missing(Source.Name, sourceRows?[row] ?? row, nameof(data));
            var position = Levels.IndexOf(key);
            if (position < 0 && UnknownLevel is null)
            {
                throw new ArgumentException($"Unknown level of '{Source.Name}' at row {sourceRows?[row] ?? row}.", nameof(data));
            }

            codes[row] = position < 0 ? Levels.Keys.Count - 1 : position;
        }

        return codes;
    }

    // A custom comparer can implement both interfaces with different rules. Only normalize known equivalents.
    private static CategoryComparers<string> Membership(CategoryComparers<string> rules)
    {
        if (rules.Equality == EqualityComparer<string>.Default)
        {
            return new(StringComparer.Ordinal);
        }

        if (rules.Sort == Comparer<string>.Default)
        {
            return new(StringComparer.CurrentCulture);
        }

        if (rules.Sort is StringComparer comparer && (StringComparer.IsWellKnownOrdinalComparer(comparer, out _)
            || StringComparer.IsWellKnownCultureAwareComparer(comparer, out _, out _)))
        {
            return new(comparer);
        }

        return rules with { IsExplicit = false };
    }
}
