// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>Equally weighted draws from the predictions of several models, in proportion to the model weights.</summary>
/// <remarks>
/// Every draw comes whole from one model, so it keeps the dependence between its values. The draws are in random order
/// in a single chain, so a summary has no R-hat and no effective sample size. Check those for each model.
/// </remarks>
public sealed class MixedPredictions : DrawSet
{
    internal MixedPredictions(VariableDraws[] variables, string[] models, ulong seed)
        : base(variables, order: RowOrder.SelectedAcrossChains) => (Models, Seed) = (Array.AsReadOnly(models), seed);

    /// <summary>Gets the name of the model that each draw comes from, in draw order.</summary>
    public IReadOnlyList<string> Models { get; }
    /// <summary>Gets the seed that selected the draws.</summary>
    public ulong Seed { get; }

    internal static MixedPredictions Mix(Predictions[] predictions, VariableDraws[] templates,
        (string Name, double Weight)[] models, ulong seed, CancellationToken cancellationToken)
    {
        foreach (var template in templates)
        {
            CheckAnswers(template.Name);
            var reference = template;
            var index = 0;
            for (var k = 1; k < predictions.Length; k++)
            {
                var candidate = predictions[k][template.Name];
                if (Difference(reference, candidate) is { } reason)
                {
                    throw Differs(template.Name, index, k, reason);
                }

                // The first model may have no labels. Use the first labeled prediction to check the rest.
                if (reference.Dimension?.HasLabels != true && candidate.Dimension is { HasLabels: true })
                {
                    reference = candidate;
                    index = k;
                }
            }
        }

        var rows = SelectRows(predictions, models, seed);
        var variables = Array.ConvertAll(templates, variable => new VariableDraws(1, rows.Length, variable.Name,
            variable.Length, variable.Dimension, variable.Schema, variable.IsDeterministic));
        foreach (var variable in variables)
        {
            var inputs = Array.ConvertAll(predictions, source => source[variable.Name]);
            for (var i = 0; i < rows.Length; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                variable.CopyRowFrom(inputs[rows[i].Model], rows[i].Row, 0, i);
            }
        }

        return new MixedPredictions(variables, Array.ConvertAll(rows, row => models[row.Model].Name), seed);

        // A simulated answer is a position in a list of labels. A count from another model has no labels, so compare with the
        // first model that has some.
        void CheckAnswers(string name)
        {
            var labels = Array.ConvertAll(predictions, source => source[name].Simulation?.Answers);
            var labeled = Math.Max(Array.FindIndex(labels, list => list is not null), 0);
            for (var k = labeled + 1; k < labels.Length; k++)
            {
                if (AnswerLabels.Mismatch(labels[labeled], labels[k]) is { } reason)
                {
                    throw Differs(name, labeled, k, reason);
                }
            }
        }

        ArgumentException Differs(string name, int first, int second, string reason) => new($"Cannot mix {PlanText.Show(name)} from " +
            $"{PlanText.Show(models[first].Name)} and {PlanText.Show(models[second].Name)}. {reason}", nameof(predictions));
    }

    private static string? Difference(VariableDraws first, VariableDraws second)
    {
        if (first.Length != second.Length)
        {
            return $"One has {first.Length} elements and the other has {second.Length}.";
        }

        // Rows of several values are side by side, so another row length would pair values of different rows.
        var (columns, others) = (first.Dimension?.RowLength ?? 1, second.Dimension?.RowLength ?? 1);
        if (columns != others)
        {
            return $"The number of values in each row is {columns} in one and {others} in the other.";
        }

        if (first.IsDeterministic != second.IsDeterministic)
        {
            return "One is an expected response or a calculation and the other is simulated.";
        }

        if ((first.CategoryTrials is null) != (second.CategoryTrials is null))
        {
            return "Only one prediction gives counts by category.";
        }

        if (!first.CategoryTrials.AsSpan().SequenceEqual(second.CategoryTrials))
        {
            return "The trial totals for the category counts differ.";
        }

        if (first.Dimension is { HasLabels: true } left && second.Dimension is { HasLabels: true } right)
        {
            for (var i = 0; i < first.Length; i++)
            {
                if (left.ElementLabel(i) != right.ElementLabel(i))
                {
                    return $"The names of element {i} differ.";
                }
            }
        }

        return null;
    }

    private static (int Model, int Row)[] SelectRows(Predictions[] sources, (string Name, double Weight)[] models,
        ulong seed)
    {
        var sizes = Array.ConvertAll(sources, source => checked(source.Chains * source.Draws));
        var rows = new (int, int)[sizes.Min()];
        // Update zero has no resampling of its own, so this stream is separate from those of UpdatedPosterior.
        var rng = InferenceStreams.Create(seed, InferenceOperation.Resample, 0, 0);
        var offset = rng.NextDouble();
        var total = 0.0;
        var next = 0;
        for (var k = 0; k < sizes.Length; k++)
        {
            // Points one apart on a line of rows.Length, shared among the models by weight, give each model its count.
            total += models[k].Weight;
            var end = k == sizes.Length - 1 ? rows.Length
                : Math.Clamp((int)Math.Ceiling(total * rows.Length - offset), next, rows.Length);
            var count = end - next;
            // Whole numbers spread the rows evenly over the chains and never select one twice, because count <= size.
            var start = (long)(rng.NextDouble() * sizes[k]);
            for (var i = 0; i < count; i++)
            {
                rows[next++] = (k, (int)((i * (long)sizes[k] + start) / count));
            }
        }

        // A caller that takes only the first draws must still get a mix.
        rng.Shuffle<(int, int)>(rows);
        return rows;
    }
}
