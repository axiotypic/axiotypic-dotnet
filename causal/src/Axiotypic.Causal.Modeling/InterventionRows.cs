// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Modeling;
using Axiotypic.Numerics;

namespace Axiotypic.Causal.Modeling;

internal static class InterventionRows
{
    internal static OutcomePlan? CreatePlan(ModelCheck report, ReadOnlyDataFrame snapshot, string exposure,
        List<ModelDiagnostic> findings)
    {
        var treatment = report.Question!.Treatment;
        var column = snapshot[exposure]!;
        var levels = new byte[column.Length];
        int second = MarkLevels(column, levels);
        if (second < 0)
        {
            findings.Add(new(ModelCode.NonBinaryTreatment, "Supply exactly two observed treatment levels.",
                [treatment], sourceName: exposure));
            return null;
        }

        var schema = report.Specification.Design.Schema;
        ReadOnlySeries[] baseline = [.. schema.Inputs.Where(input => input.Name != exposure)
            .Select(input => snapshot[input.Name]!)];
        int missing = FirstUnsupportedRow(baseline, levels);
        if (missing >= 0)
        {
            findings.Add(new(ModelCode.EmptyStratum, "Both treatment levels must occur for this combination of baseline inputs.",
                [.. report.Inputs.Where(v => v != treatment)], sourceName: exposure, row: missing));
            return null;
        }

        if (!report.Passed)
        {
            return null;
        }

        // Repeat the actual typed treatment value, retaining its categories. Only the new matrices survive binding.
        var treatmentFrame = ReadOnlyDataFrame.Create(column);
        var indices = new int[column.Length];
        var firstRows = Transform();
        Array.Fill(indices, second);
        var secondRows = Transform();

        // Every treatment has a main effect. If the encoding collapses both levels, no row can distinguish them.
        if (firstRows.RowSpan(0).SequenceEqual(secondRows.RowSpan(0)))
        {
            findings.Add(new(ModelCode.UnsupportedTerm, "Choose an encoding that distinguishes the treatment levels.",
                [treatment], ModelSeverity.Unverified, exposure));
            return null;
        }

        return new(report, Key(column.GetValue(0)), Key(column.GetValue(second)), firstRows, secondRows);

        DesignMatrix Transform()
        {
            var repeated = treatmentFrame.TakeRows(indices)[0];
            return schema.Transform(ReadOnlyDataFrame.Create([repeated, .. baseline]));
        }
    }

    // The two bits record presence in each stratum. Return a representative row for the second level.
    private static int MarkLevels(ReadOnlySeries column, byte[] levels)
    {
        if (levels.Length == 0)
        {
            return -1;
        }

        var first = Key(column.GetValue(0));
        int second = -1;
        SeriesValue other = default;
        for (int i = 0; i < levels.Length; i++)
        {
            var value = Key(column.GetValue(i));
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

    private static int FirstUnsupportedRow(ReadOnlySeries[] baseline, byte[] levels)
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
            groups.Clear();
            for (int i = 0; i < strata.Length; i++)
            {
                var key = (strata[i], Key(column.GetValue(i)));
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

    // SeriesValue compares bits. Both signs of numeric zero represent the same observed value.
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
