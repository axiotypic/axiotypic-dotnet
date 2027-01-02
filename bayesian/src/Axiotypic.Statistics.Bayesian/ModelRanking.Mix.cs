// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Bayesian;

public sealed partial class ModelRanking
{
    /// <summary>Mixes the predictions of the models by their weights.</summary>
    /// <param name="predictions">The predictions of every model in the ranking, under the same names.</param>
    /// <param name="seed">The seed that selects the draws.</param>
    /// <param name="cancellationToken">Stops the copying.</param>
    /// <returns>As many draws as the model with the fewest has. No draw of a model occurs twice.</returns>
    /// <remarks>
    /// The number of draws from each model is its weight times the total, rounded up or down at random. The mix has the
    /// variables that every model predicts and leaves out the others. It also leaves out the coefficients of a design,
    /// because two models can have different predictors. Predict the same rows in the same order with every model. Element
    /// names must agree wherever supplied. Check the order of unnamed elements yourself. Mix category counts only with
    /// counts that use the same number of trials in each row.
    /// </remarks>
    /// <exception cref="ArgumentException">
    /// The names are not those of the ranking, or a model has weighted draws. Or the models have no variable in common,
    /// or a variable has another length, another number of values in each row or other element names in one of them, or
    /// is an expected response in one and a simulated or observed quantity in another. Category counts must agree
    /// on the number of trials per row and cannot be mixed with probabilities.
    /// </exception>
    public MixedPredictions MixPredictions(IEnumerable<KeyValuePair<string, Predictions>> predictions, ulong seed,
        CancellationToken cancellationToken = default)
    {
        var sources = Match(Named(predictions, nameof(predictions)));

        // Coefficients that a model calculates are among its expected responses. They belong to the predictors of that model.
        var templates = sources[0].Variables
            .Where(variable => sources.All(s => s.FindVariable(variable.Name) is { Schema: null })).ToArray();
        if (templates.Length == 0)
        {
            throw new ArgumentException("The models predict no variable in common.", nameof(predictions));
        }

        return MixedPredictions.Mix(sources, templates, Models.Select(m => (m.Name, m.Weight)).ToArray(), seed,
            cancellationToken);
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
}
