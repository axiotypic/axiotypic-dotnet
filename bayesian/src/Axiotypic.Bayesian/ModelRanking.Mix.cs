// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Modeling;
using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.Bayesian;

public sealed partial class ModelRanking
{
    /// <summary>Mixes the predictions of the models by their weights.</summary>
    /// <param name="predictions">The predictions of every model in the ranking, under the same names.</param>
    /// <param name="seed">The seed that selects the draws.</param>
    /// <param name="cancellationToken">Stops the copying.</param>
    /// <returns>As many draws as the model with the fewest has. No draw of a model occurs twice.</returns>
    /// <remarks>
    /// The number of draws from each model is its weight times the total, rounded up or down at random. The mix has the
    /// variables that every model predicts and leaves out the others. Predict the same rows in the same order with every
    /// model. Element names must agree wherever supplied. Check the order of unnamed elements yourself.
    /// </remarks>
    /// <exception cref="ArgumentException">
    /// The names are not those of the ranking, or a model has weighted draws. Or the models have no variable in common,
    /// or a variable has another length, another number of values in each row or other element names in one of them, or
    /// is an expected response in one and a simulated or observed quantity in another.
    /// </exception>
    public MixedPredictions MixPredictions(IEnumerable<KeyValuePair<string, Predictions>> predictions, ulong seed,
        CancellationToken cancellationToken = default)
    {
        var sources = Match(Named(predictions, nameof(predictions)));
        var templates = sources[0].Variables.Where(variable => sources.All(s => s.FindVariable(variable.Name) is not null))
            .ToArray();
        if (templates.Length == 0)
        {
            throw new ArgumentException("The models predict no variable in common.", nameof(predictions));
        }

        foreach (var template in templates)
        {
            var reference = template;
            var index = 0;
            for (var k = 1; k < sources.Length; k++)
            {
                var candidate = sources[k][template.Name];
                if (Difference(reference, candidate) is { } reason)
                {
                    throw new ArgumentException($"Cannot mix {PlanText.Show(template.Name)} from " +
                        $"{PlanText.Show(Models[index].Name)} and {PlanText.Show(Models[k].Name)}. {reason}", nameof(predictions));
                }

                // The highest-ranked model may have no labels. Use the first labeled prediction to check the rest.
                if (reference.Dimension?.HasLabels != true && candidate.Dimension is { HasLabels: true })
                {
                    reference = candidate;
                    index = k;
                }
            }
        }

        var rows = SelectRows(sources, seed);
        var variables = Array.ConvertAll(templates, variable => new VariableDraws(1, rows.Length, variable.Name,
            variable.Length, variable.Dimension, variable.Schema, variable.IsDeterministic));
        foreach (var variable in variables)
        {
            var inputs = Array.ConvertAll(sources, source => source[variable.Name]);
            for (var i = 0; i < rows.Length; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                variable.CopyRowFrom(inputs[rows[i].Model], rows[i].Row, 0, i);
            }
        }

        return new MixedPredictions(variables, Array.ConvertAll(rows, row => Models[row.Model].Name), seed);
    }

    // Puts the predictions in the order of the ranking.
    private Predictions[] Match(KeyValuePair<string, Predictions>[] predictions)
    {
        var lookup = new Dictionary<string, Predictions>(predictions, StringComparer.Ordinal);
        var sources = new Predictions[Models.Count];
        for (var k = 0; k < sources.Length; k++)
        {
            var name = Models[k].Name;
            if (!lookup.Remove(name, out var source))
            {
                throw new ArgumentException($"Supply the predictions of {PlanText.Show(name)}.", nameof(predictions));
            }

            if (source.Importance is not null)
            {
                throw new ArgumentException($"The draws of {PlanText.Show(name)} have weights. Call Resample on the " +
                    "updated posterior and predict from the result.", nameof(predictions));
            }

            sources[k] = source;
        }

        return lookup.Count == 0 ? sources : throw new ArgumentException(
            $"The ranking has no model named {PlanText.Show(lookup.Keys.First())}.", nameof(predictions));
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

    private (int Model, int Row)[] SelectRows(Predictions[] sources, ulong seed)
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
            total += Models[k].Weight;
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
