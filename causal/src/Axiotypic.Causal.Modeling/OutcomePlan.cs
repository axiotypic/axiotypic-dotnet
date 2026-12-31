// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Causal.Modeling;

/// <summary>A checked binary comparison over the original training rows, with equal weight per row.</summary>
public sealed class OutcomePlan
{
    private readonly (DesignMatrix Rows, Contrast? Difference) _first;
    private readonly (DesignMatrix Rows, Contrast? Difference) _second;
    private readonly IReadOnlyDictionary<SeriesValue, int>? _aliases;

    internal OutcomePlan(ModelCheck report, SeriesValue first, SeriesValue second,
        (DesignMatrix Rows, Contrast? Difference) firstDesign, (DesignMatrix Rows, Contrast? Difference) secondDesign,
        IReadOnlyDictionary<SeriesValue, int>? aliases)
    {
        Report = report;
        TreatmentLevels = [first, second];
        _first = firstDesign;
        _second = secondDesign;
        _aliases = aliases;
        Target = FormattableString.Invariant($"All {_first.Rows.RowCount} training rows, equally weighted");
    }

    /// <summary>Gets the passing outcome check with its adjustment formula.</summary>
    public ModelCheck Report { get; }

    /// <summary>Gets the training specification used to encode both interventions.</summary>
    public RegressionSpec Specification => Report.Specification;

    /// <summary>Gets the first observed value of each treatment level in order of appearance.</summary>
    public IReadOnlyList<SeriesValue> TreatmentLevels { get; }

    /// <summary>Gets the fixed target population and weighting rule.</summary>
    public string Target { get; }

    /// <summary>Chooses the direction of subtraction. Supply the two observed levels in their original column type.</summary>
    /// <exception cref="ArgumentException">A value is absent from the data or both values select the same level.</exception>
    public OutcomeComparison Compare(SeriesValue treated, SeriesValue control)
    {
        int index = Index(treated, nameof(treated));
        if (index == Index(control, nameof(control)))
        {
            throw new ArgumentException("Choose two different treatment levels.", nameof(control));
        }

        return index == 0
            ? new(this, TreatmentLevels[0], TreatmentLevels[1], _first.Rows, _second.Rows, _first.Difference)
            : new(this, TreatmentLevels[1], TreatmentLevels[0], _second.Rows, _first.Rows, _second.Difference);
    }

    private int Index(SeriesValue value, string parameter)
    {
        value = InterventionRows.Key(value);
        if (value == TreatmentLevels[0])
        {
            return 0;
        }

        if (value == TreatmentLevels[1])
        {
            return 1;
        }

        return _aliases is not null && _aliases.TryGetValue(value, out int index) ? index
            : throw new ArgumentException("Choose an observed treatment level of the original type.", parameter);
    }
}
