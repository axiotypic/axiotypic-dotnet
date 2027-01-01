// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using Axiotypic.Statistics.Modeling.Tables;

namespace Axiotypic.Statistics.Categorical;

/// <summary>An ordered factorization of one joint table. Each step adds one or more responses together.</summary>
public sealed class RecursiveSpec
{
    private RecursiveSpec(ImmutableArray<LogLinearSpec> stages) => Stages = stages;

    /// <summary>Gets the cumulative models, starting with the model of the first block.</summary>
    public IReadOnlyList<LogLinearSpec> Stages { get; }

    /// <summary>Copies the sequence and checks its axes, conditioning, support and denominators.</summary>
    /// <remarks>The first stage specifies the sampling experiment. Subsequent stages must condition on all earlier axes.
    /// Model the desired parents by the terms involving the new block. The last table supplies the joint cell order.</remarks>
    /// <exception cref="ArgumentException">The sequence is empty, an axis recurs as a response, a denominator is
    /// undefined, or the preceding table is not the corresponding margin.</exception>
    public static RecursiveSpec Create(params LogLinearSpec[] stages) =>
        TryCreate(stages, out var spec, out var reason) ? spec : throw new ArgumentException(reason, nameof(stages));

    /// <summary>Checks whether the models can form one joint distribution, without fitting them.</summary>
    /// <param name="stages">The first sampling experiment and each larger table in order. Reuse the same axis objects.
    /// Each later table fixes all earlier axes and adds one or more responses. The method copies the array.</param>
    /// <param name="spec">The ordered specification on success, otherwise null.</param>
    /// <param name="ineligibility">The first problem with the sequence, or null on success. Stage numbers start at zero.</param>
    /// <returns>True if the order, support and observed denominators agree.</returns>
    /// <exception cref="ArgumentNullException">The array or a stage is null.</exception>
    public static bool TryCreate(LogLinearSpec[] stages, [NotNullWhen(true)] out RecursiveSpec? spec,
        [NotNullWhen(false)] out string? ineligibility)
    {
        ArgumentNullException.ThrowIfNull(stages);
        var copy = stages.ToImmutableArray();
        ineligibility = Check(copy);
        spec = ineligibility is null ? new RecursiveSpec(copy) : null;
        return ineligibility is null;
    }

    private static string? Check(ImmutableArray<LogLinearSpec> stages)
    {
        if (stages.Length == 0)
            return "Supply at least one stage.";
        for (var i = 0; i < stages.Length; i++)
        {
            var stage = stages[i];
            ArgumentNullException.ThrowIfNull(stage, nameof(stages));
            var table = stage.Table;
            if (table.Total == 0 || table.Axes.Count == stage.Sample.FixedAxes.Count)
                return $"Stage {i} needs observations and a response.";
            if (i == 0)
                continue;
            var earlier = stages[i - 1].Table;
            var sample = stage.Sample;
            if (sample.FixedAxes.Count != earlier.Axes.Count || !earlier.Axes.All(sample.FixedAxes.Contains))
                return $"Stage {i} must condition on exactly the earlier axes.";

            // A fixed total is already the required margin, but the two tables may order its axes differently.
            var strata = TableModels.MarginMap(earlier, sample.FixedAxes);
            for (var cell = 0; cell < strata.Length; cell++)
            {
                var stratum = strata[cell];
                if (sample.StratumSupport[stratum] != earlier.Support[cell])
                    return $"Stage {i} has incompatible support at preceding cell {cell}.";
                if (sample.FixedTotals[stratum] != earlier.Counts[cell])
                    return $"The denominator at stage {i} differs from the count at preceding cell {cell}.";
                if (sample.IsEmptyStratum(stratum))
                    return $"Stage {i} has a zero denominator at possible preceding cell {cell}.";
            }
        }

        return null;
    }
}
