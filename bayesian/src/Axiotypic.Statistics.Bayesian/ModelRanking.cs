// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Axiotypic.Content;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>Any number of models, from the best to the worst at predicting left-out data, with a weight for each.</summary>
/// <remarks>
/// Stacking chooses weights for combining the models' predictions. A weight of 0.7 gives that model a 70%
/// share in the predictive mixture. It does not give a probability that the model is true.
/// <para>
/// The best of several models tends to look better than it is, because luck helps to decide which one comes first. See
/// McLatchie and Vehtari (2024), https://doi.org/10.1007/s11222-024-10442-4. The effect grows with the number of models.
/// </para>
/// </remarks>
public sealed partial class ModelRanking : IContentSource
{
    private ModelRanking(RankedModel[] models) => Models = Array.AsReadOnly(models);

    /// <summary>Gets the models in order of expected log predictive density, largest first. Ties keep the given order.</summary>
    public IReadOnlyList<RankedModel> Models { get; }
    /// <summary>Gets the estimation method of every score.</summary>
    public PredictiveCriterion Criterion => Models[0].Score.Criterion;
    /// <summary>Gets whether <see cref="RankedModel.IsClearlyWorse"/> is true for every model but the best one.</summary>
    public bool HasClearBest => Models.Skip(1).All(model => model.IsClearlyWorse);

    /// <summary>Ranks models of the same data by their scores and finds the weight of each by stacking.</summary>
    /// <param name="scores">The name and the score of each model.</param>
    /// <remarks>
    /// The scores must pass the checks of <see cref="ModelComparison.Compare"/>. The weights maximize the expected log
    /// predictive density of a mix of the models. See
    /// <see href="https://doi.org/10.1214/17-BA1091">Yao et al. (2018)</see>, section 2.1. No other weights raise its mean
    /// over the units by more than 1e-9. When several sets of weights are equally good, as with
    /// two copies of one model, only the totals have a meaning. The weights are equal if no unit has trials.
    /// </remarks>
    /// <exception cref="ArgumentException">
    /// There are no scores, a name is blank or repeated, or two scores have different criteria or different data. The
    /// message names the two models.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// A score comes from a file. The file does not hold the observed values, so they cannot be compared.
    /// </exception>
    /// <exception cref="ArithmeticException">The search for the weights did not converge.</exception>
    /// <exception cref="OverflowException">The square matrix of model pairs is too large for an array.</exception>
    public static ModelRanking Create(IEnumerable<KeyValuePair<string, PredictiveScore>> scores)
    {
        var models = Named(scores, nameof(scores));
        if (models.Length == 0)
        {
            throw new ArgumentException("Supply at least one score.", nameof(scores));
        }

        foreach (var (name, score) in models)
        {
            if (score.Target.Data is null)
            {
                throw new InvalidOperationException($"TrainingDataRequired. The score of {PlanText.Show(name)} comes from a " +
                    "file, which does not hold the observed values, so the ranking cannot check that all models have the same ones.");
            }
        }

        // A score without labels can match either of two conflicting lists. Keep the first labeled score as
        // the reference once the other checks have established that it describes the same observations.
        var first = models[0];
        foreach (var (name, score) in models.AsSpan(1))
        {
            var reason = first.Value.Criterion != score.Criterion ? "One score is PSIS-LOO and the other is WAIC."
                : first.Value.Target.Mismatch(score.Target);
            if (reason is not null)
            {
                throw new ArgumentException(
                    $"Cannot rank {PlanText.Show(first.Key)} with {PlanText.Show(name)}. {reason}", nameof(scores));
            }

            if (first.Value.Target.Answers is null && score.Target.Answers is not null)
            {
                first = KeyValuePair.Create(name, score);
            }
        }

        // This sort keeps the order of ties.
        models = [.. models.OrderByDescending(model => model.Value.Elpd)];
        // Every mix predicts a unit without trials equally well. Leave it out, so that it does not weaken the limit on the mean.
        // If there are no other units, nothing tells the models apart, and a solver would only see rounding or supplied values.
        var weights = first.Value.UnitCount == 0
            ? Array.ConvertAll(models, _ => 1.0 / models.Length)
            : StackingWeights.Solve(Array.ConvertAll(models, model =>
                model.Value.KeepUnitsWithTrials([.. model.Value.Pointwise.Select(unit => unit.Elpd)])));

        return new ModelRanking([.. models.Select((model, i) => new RankedModel(model.Key, model.Value,
            ModelComparison.Compare(models[0].Value, model.Value), weights[i]))]);
    }

    /// <summary>Describes the ranking as a table, with a callout for each warning and each doubt below it.</summary>
    /// <param name="options">The culture for the numbers.</param>
    /// <returns>
    /// A table with every model, a warning for each score that is unreliable, and a note for each reason to doubt the order.
    /// </returns>
    /// <remarks>
    /// Scores have two decimals, or six significant digits from 1E+10. <see cref="ContentOptions.MaxDigits"/> and
    /// <see cref="ContentOptions.MaxRows"/> have no effect.
    /// </remarks>
    public RichContent ToContent(ContentOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var best = Models[0].Score;
        var units = best.UnitCount;
        RichText[][] rows = [.. Models.Select(model => (RichText[])
            [
                model.Name,
                Number(model.Score.Elpd),
                Number(model.Comparison.ElpdDifference),
                Number(model.Comparison.StandardError),
                ContentNumbers.Show(model.Weight, "F2", options),
                options.Text($"{model.Score.WarningCount:D}"),
            ])];
        string[] columns = ["ELPD", "Difference", "Paired SE", "Weight", "Warnings"];
        var criterion = Criterion == PredictiveCriterion.Waic ? "WAIC" : "PSIS-LOO";
        var omitted = PredictiveScore.DescribeOmittedUnits(best.Pointwise.Count - units, options);
        var table = new TableBlock(
            [new TableHeading("Model"), .. columns.Select(name => new TableHeading(name, CellAlignment.End))],
            rows)
        {
            Title = options.Text($"Models ranked by {criterion} on {units} {(units == 1 ? "unit" : "units")}, best first."),
            Notes = ContentNumbers.NeedNote(rows) ? [ContentNumbers.UnavailableNote, .. omitted] : omitted,
        };
        return RichContent.Create([
            table,
            .. Models.Where(model => model.Score.WarningCount != 0)
                .Select(model => new CalloutBlock(CalloutKind.Warning, DescribeWarnings(model, units, options))),
            .. (HasClearBest ? [] : Doubts(units)).Select(doubt => new CalloutBlock(CalloutKind.Note, doubt)),
        ]);

        // Two decimals suit a log score. A very large one would fill the line.
        RichText Number(double value) => ContentNumbers.Show(value, Math.Abs(value) < 1e10 ? "F2" : "G6", options);
    }

    /// <summary>Writes the content from <see cref="ToContent"/> as plain text in the invariant culture.</summary>
    /// <returns>The text. Each line ends with <c>\n</c>.</returns>
    /// <remarks>For the culture of the machine, use <see cref="ToString(IFormatProvider)"/> with <see langword="null"/>.</remarks>
    public override string ToString() => TextContentWriter.Render(this);

    /// <summary>Writes the content from <see cref="ToContent"/> as plain text. The layout can change between versions.</summary>
    /// <param name="provider">The culture for the numbers, or <see langword="null"/> for the current one.</param>
    /// <returns>The text. Each line ends with <c>\n</c>.</returns>
    public string ToString(IFormatProvider? provider) =>
        TextContentWriter.Render(this, new ContentOptions { FormatProvider = provider ?? CultureInfo.CurrentCulture });

    private RichText DescribeWarnings(RankedModel model, int units, ContentOptions options)
    {
        var count = model.Score.WarningCount;
        var start = options.Text($"The score of '{model.Name}' is unreliable. {count} of {units} units {(count == 1 ? "has" : "have")} ");
        if (Criterion == PredictiveCriterion.Waic)
        {
            return start + "a log likelihood that varies too much between draws.";
        }

        var largest = model.Score.Pointwise.Where(unit => unit.HasWarning).Max(unit => unit.ParetoK!.Value);
        return start + "a Pareto k at or above the limit. " + (double.IsInfinity(largest)
            ? "For at least one, it could not be estimated."
            : options.Text($"The largest is {largest:F2}."));
    }

    private IEnumerable<string> Doubts(int units)
    {
        var close = string.Join(", ", Models.Skip(1).Where(model => !model.IsClearlyWorse).Select(model => $"'{model.Name}'"));
        yield return units switch
        {
            0 => "No unit has trials, so the scores say nothing about the models.",
            1 => "A single unit gives no standard error, so the order can be due to chance.",
            _ => $"Not clearly worse than '{Models[0].Name}': {close}. " +
                "Each difference is at most 4 or at most twice its standard error, so it can be due to chance.",
        };
        if (Models.Count > 2)
        {
            yield return "The best of several models tends to look better than it is, because luck helps to decide which one comes first.";
        }
    }

    private static KeyValuePair<string, T>[] Named<T>(IEnumerable<KeyValuePair<string, T>> items, string parameter)
        where T : class
    {
        ArgumentNullException.ThrowIfNull(items, parameter);
        KeyValuePair<string, T>[] models = [.. items];
        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (name, value) in models)
        {
            if (string.IsNullOrWhiteSpace(name))
            {
                throw new ArgumentException("Give each model a name.", parameter);
            }

            if (!names.Add(name))
            {
                throw new ArgumentException($"The name {PlanText.Show(name)} is repeated.", parameter);
            }

            if (value is null)
            {
                throw new ArgumentException($"The value for {PlanText.Show(name)} is null.", parameter);
            }
        }

        return models;
    }
}
