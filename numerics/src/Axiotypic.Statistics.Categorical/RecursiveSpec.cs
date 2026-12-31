// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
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
    public static RecursiveSpec Create(params LogLinearSpec[] stages)
    {
        ArgumentNullException.ThrowIfNull(stages);
        if (stages.Length == 0)
            throw new ArgumentException("Supply at least one stage.", nameof(stages));
        for (var i = 0; i < stages.Length; i++)
        {
            var stage = stages[i];
            ArgumentNullException.ThrowIfNull(stage, nameof(stages));
            var table = stage.Table;
            if (table.Total == 0 || table.Axes.Count == stage.Sample.FixedAxes.Count)
                throw new ArgumentException($"Stage {i} needs observations and a response.", nameof(stages));
            if (i == 0)
                continue;
            var earlier = stages[i - 1].Table;
            if (stage.Sample.FixedAxes.Count != earlier.Axes.Count || !earlier.Axes.All(stage.Sample.FixedAxes.Contains))
                throw new ArgumentException($"Stage {i} must condition on exactly the earlier axes.", nameof(stages));
            var margin = table.Project([.. earlier.Axes]);
            if (!margin.Counts.SequenceEqual(earlier.Counts))
                throw new ArgumentException($"The denominators at stage {i} differ from the earlier counts.", nameof(stages));
            for (var cell = 0; cell < margin.Counts.Length; cell++)
            {
                if (margin.Support[cell] != earlier.Support[cell] || (margin.Support[cell] && margin.Counts[cell] == 0))
                    throw new ArgumentException($"Stage {i} has incompatible support or an empty profile.", nameof(stages));
            }
        }

        return new RecursiveSpec([.. stages]);
    }
}
