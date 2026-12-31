// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;
using Axiotypic.Numerics;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Causal.Modeling;

internal static class InterventionRows
{
    internal static OutcomePlan? CreatePlan(ModelCheck report, ReadOnlyDataFrame snapshot, ModelSource source,
        List<ModelDiagnostic> findings)
    {
        var treatment = report.Question!.Treatment;
        var exposure = source.Name;
        var column = snapshot[exposure]!;
        var design = report.Specification.Design;
        var levels = new byte[column.Length];
        int second = MarkLevels(column, design, levels);
        if (second < 0)
        {
            findings.Add(new(ModelCode.NonBinaryTreatment, "Supply exactly two observed treatment levels.",
                [treatment], sourceName: exposure));
            return null;
        }

        var schema = design.Schema;
        ReadOnlySeries[] baseline = [.. schema.Inputs.Where(input => input.Name != exposure)
            .Select(input => snapshot[input.Name]!)];
        int missing = FirstUnsupportedRow(baseline, design, levels);
        if (missing >= 0)
        {
            findings.Add(new(ModelCode.EmptyStratum, "Both treatment levels must occur for this combination of baseline inputs.",
                [.. report.Inputs.Where(v => v != treatment)], sourceName: exposure, row: missing));
            return null;
        }

        // Repeat the actual typed treatment value, retaining its categories.
        var treatmentFrame = ReadOnlyDataFrame.Create(column);
        var indices = new int[column.Length];
        var firstRows = Transform();
        Array.Fill(indices, second);
        var secondRows = Transform();

        // The two levels must be distinct both in the design and as arguments to Compare.
        if (firstRows.RowSpan(0).SequenceEqual(secondRows.RowSpan(0)) || !TryIndexCategories(column, levels, out var aliases))
        {
            findings.Add(new(ModelCode.UnsupportedTerm, "Choose an encoding that distinguishes the treatment levels.",
                [treatment], ModelSeverity.Unverified, exposure));
            return null;
        }

        Contrast? forward = null, reverse = null;
        if (report.Specification.Response is GaussianResponse)
        {
            var weights = AverageDifference(firstRows, secondRows, source);
            if (weights is null)
            {
                findings.Add(new(ModelCode.UnsupportedTerm,
                    "A Gaussian contrast weight overflowed or rounded to zero. Rescale the inputs and bind again.",
                    [treatment], ModelSeverity.Unverified, exposure));
                return null;
            }

            // Contrast.Linear copies the weights. Reuse the buffer for the other direction.
            forward = Contrast.Linear(schema, weights);
            for (int i = 0; i < weights.Length; i++)
            {
                weights[i] = -weights[i];
            }

            reverse = Contrast.Linear(schema, weights);
        }

        // A failed graph check rules out a plan, but the data checks above must still run and report.
        return !report.Passed ? null : new(report, Key(column.GetValue(0)), Key(column.GetValue(second)),
            (firstRows, forward), (secondRows, reverse), aliases);

        DesignMatrix Transform()
        {
            var repeated = treatmentFrame.TakeRows(indices)[0];
            return schema.Transform(ReadOnlyDataFrame.Create([repeated, .. baseline]));
        }
    }

    private static double[]? AverageDifference(DesignMatrix first, DesignMatrix second, ModelSource treatment)
    {
        var weights = new double[first.ColumnCount];
        foreach (var term in treatment.Terms)
        {
            // Only interaction columns can change the difference from one row to the next.
            int count = term.Kind == TermKind.Interaction ? first.RowCount : 1;
            foreach (int column in term.ColumnIndices)
            {
                // Add the two finite entries separately. Even one pair can overflow before averaging.
                var sum = new ExactDouble.FiniteSum();
                for (int row = 0; row < count; row++)
                {
                    sum.Add(first[row, column]);
                    sum.Add(-second[row, column]);
                }

                weights[column] = sum.Scale(1, count);
                // A nonzero sum of finite doubles has magnitude at least double.Epsilon.
                // Dividing by the row count can round it to zero.
                if (!double.IsFinite(weights[column]) || (weights[column] == 0 && count > 1 && sum.Scale(1, 1) != 0))
                {
                    return null;
                }
            }
        }

        return weights;
    }

    // The training comparer can give several observed spellings the same level. A SeriesValue must
    // still identify only one level, even for categories with a custom equality rule.
    private static bool TryIndexCategories(ReadOnlySeries column, byte[] levels, out Dictionary<SeriesValue, int>? aliases)
    {
        aliases = null;
        if (!column.IsCategorical)
        {
            return true;
        }

        aliases = [];
        for (int i = 0; i < levels.Length; i++)
        {
            var value = Key(column.GetValue(i));
            int index = levels[i] - 1;
            if (!aliases.TryAdd(value, index) && aliases[value] != index)
            {
                return false;
            }
        }

        return true;
    }

    // The two bits record presence in each stratum. Return a representative row for the second level.
    private static int MarkLevels(ReadOnlySeries column, DesignMatrix design, byte[] levels)
    {
        if (levels.Length == 0)
        {
            return -1;
        }

        var term = column.IsCategorical ? design.Schema.Term(column.Name!) : null;
        var first = GroupKey(column, design, term, 0);
        int second = -1;
        SeriesValue other = default;
        for (int i = 0; i < levels.Length; i++)
        {
            var value = GroupKey(column, design, term, i);
            if (value == first)
            {
                levels[i] = 1;
                continue;
            }

            if (second < 0)
            {
                second = i;
                other = value;
            }
            else if (value != other)
            {
                return -1;
            }

            levels[i] = 2;
        }

        return second;
    }

    private static int FirstUnsupportedRow(ReadOnlySeries[] baseline, DesignMatrix design, byte[] levels)
    {
        if (baseline.Length == 0)
        {
            return -1;
        }

        // Refine the stratum IDs one input at a time. Space depends on rows, not the product of level counts.
        var strata = new int[levels.Length];
        Dictionary<(int, SeriesValue), int> groups = [];
        foreach (var column in baseline)
        {
            var term = column.IsCategorical ? design.Schema.Term(column.Name!) : null;
            groups.Clear();
            for (int i = 0; i < strata.Length; i++)
            {
                var key = (strata[i], GroupKey(column, design, term, i));
                if (!groups.TryGetValue(key, out int group))
                {
                    group = groups.Count;
                    groups.Add(key, group);
                }

                strata[i] = group;
            }
        }

        var support = new byte[groups.Count];
        for (int i = 0; i < strata.Length; i++)
        {
            support[strata[i]] |= levels[i];
        }

        return Array.FindIndex(strata, group => support[group] != 3);
    }

    private static SeriesValue GroupKey(ReadOnlySeries column, DesignMatrix design, Term? term, int row)
    {
        // Only a declared category set can supply custom equality. Preserve raw numeric codes even if
        // converting them to double loses precision.
        if (term?.Kind != TermKind.Categorical)
        {
            return Key(column.GetValue(row));
        }

        // The fitted main effect already applied the category comparer. Indicators have one positive
        // column, a treatment reference is all zero and the last level of sum coding is all negative.
        for (int i = 0; i < term.ColumnIndices.Count; i++)
        {
            double value = design[row, term.ColumnIndices[i]];
            if (value != 0)
            {
                return value < 0 ? -1 : i + 1;
            }
        }

        return 0;
    }

    // SeriesValue compares floating-point values by their bits. The two signs of zero represent one level.
    internal static SeriesValue Key(SeriesValue value) => value.DataType switch
    {
        SeriesDataType.Float16 when value.ToFloat16() == Half.Zero => Half.Zero,
        SeriesDataType.Float32 when value.ToFloat32() == 0 => 0f,
        SeriesDataType.Float64 when value.ToFloat64() == 0 => 0d,
        SeriesDataType.NaFloat16 when value.ToNaFloat16().Equals(NaFloat<Half>.Zero) => NaFloat<Half>.Zero,
        SeriesDataType.NaFloat32 when value.ToNaFloat32().Equals(NaFloat<float>.Zero) => NaFloat<float>.Zero,
        SeriesDataType.NaFloat64 when value.ToNaFloat64().Equals(NaFloat<double>.Zero) => NaFloat<double>.Zero,
        _ => value
    };
}
