// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Text;
using Axiotypic.Modeling;

namespace Axiotypic.Bayesian;

/// <summary>Any number of models, from the best to the worst at predicting left-out data, with a weight for each.</summary>
/// <remarks>
/// The best of several models tends to look better than it is, because luck helps to decide which one comes first. See
/// McLatchie and Vehtari (2024), https://doi.org/10.1007/s11222-024-10442-4. The effect grows with the number of models.
/// </remarks>
public sealed partial class ModelRanking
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
    /// predictive density of a mix of the models. See Yao et al. (2018), https://doi.org/10.1214/17-BA1091. No other
    /// weights raise its mean over the units by more than 1e-9. When several sets of weights are equally good, as with
    /// two copies of one model, only the totals have a meaning.
    /// </remarks>
    /// <exception cref="ArgumentException">
    /// There are no scores, a name is blank or repeated, or two scores have different criteria or different data. The
    /// message names the two models.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// A score comes from a file. The file does not hold the observed values, so they cannot be compared.
    /// </exception>
    /// <exception cref="ArithmeticException">The search for the weights did not converge.</exception>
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

        // Each check asks whether two things are equal, so comparing every score with the first covers every pair.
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
        }

        // This sort keeps the order of ties.
        models = [.. models.OrderByDescending(model => model.Value.Elpd)];
        var weights = StackingWeights.Solve(
            Array.ConvertAll(models, model => model.Value.Pointwise.Select(unit => unit.Elpd).ToArray()));
        return new ModelRanking([.. models.Select((model, i) => new RankedModel(model.Key, model.Value,
            ModelComparison.Compare(models[0].Value, model.Value), weights[i]))]);
    }

    /// <summary>Writes the ranking as a table in the current culture, with the warnings below it.</summary>
    public override string ToString() => ToString(CultureInfo.CurrentCulture);

    /// <summary>Writes the ranking as a table, with the warnings below it. The layout can change between versions.</summary>
    /// <param name="provider">The culture for the numbers, or <see langword="null"/> for the current one.</param>
    public string ToString(IFormatProvider? provider)
    {
        var units = Models[0].Score.Pointwise.Count;
        var text = new StringBuilder();
        text.Append(provider, $"Models ranked by {(Criterion == PredictiveCriterion.Waic ? "WAIC" : "PSIS-LOO")} on ")
            .Append(provider, $"{units} unit{(units == 1 ? "" : "s")}, best first.\n\n");
        AppendTable(text, [["", "ELPD", "Difference", "Paired SE", "Weight", "Warnings"], .. Models.Select(model => (string[])
            [
                PlanText.Escape(model.Name),
                Number(model.Score.Elpd),
                Number(model.Comparison.ElpdDifference),
                Number(model.Comparison.StandardError),
                model.Weight.ToString("F2", provider),
                model.Score.WarningCount.ToString(provider),
            ])]);

        foreach (var model in Models.Where(model => model.Score.WarningCount != 0))
        {
            text.Append(provider, $"\nThe score of {PlanText.Show(model.Name)} is unreliable. ")
                .Append(provider, $"{model.Score.WarningCount} of {units} units {(model.Score.WarningCount == 1 ? "has" : "have")} ");
            if (Criterion == PredictiveCriterion.Waic)
            {
                text.Append("a log likelihood that varies too much between draws.");
            }
            else
            {
                var largest = model.Score.Pointwise.Where(unit => unit.HasWarning).Max(unit => unit.ParetoK!.Value);
                text.Append("a Pareto k above the limit. ").Append(double.IsInfinity(largest)
                    ? "For at least one, it could not be estimated."
                    : string.Create(provider, $"The largest is {largest:F2}."));
            }
        }

        if (!HasClearBest)
        {
            AppendDoubts(text, units);
        }

        return text.ToString();

        // Two decimals suit a log score. A very large one would fill the line.
        string Number(double value) => double.IsNaN(value) ? "-"
            : value.ToString(Math.Abs(value) < 1e10 ? "F2" : "G6", provider);
    }

    private void AppendDoubts(StringBuilder text, int units)
    {
        var close = string.Join(", ", Models.Skip(1).Where(model => !model.IsClearlyWorse)
            .Select(model => PlanText.Show(model.Name)));
        text.Append(units == 1
            ? "\nA single unit gives no standard error, so the order can be due to chance."
            : $"\nNot clearly worse than {PlanText.Show(Models[0].Name)}: {close}. " +
                "Each difference is at most 4 or at most twice its standard error, so it can be due to chance.");
        if (Models.Count > 2)
        {
            text.Append("\nThe best of several models tends to look better than it is, because luck helps to decide which " +
                "one comes first.");
        }
    }

    private static void AppendTable(StringBuilder text, string[][] lines)
    {
        var widths = lines[0].Select((_, column) => lines.Max(line => line[column].Length)).ToArray();
        foreach (var line in lines)
        {
            text.Append(line[0].PadRight(widths[0]));
            for (var column = 1; column < line.Length; column++)
            {
                text.Append("  ").Append(line[column].PadLeft(widths[column]));
            }

            text.Append('\n');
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
