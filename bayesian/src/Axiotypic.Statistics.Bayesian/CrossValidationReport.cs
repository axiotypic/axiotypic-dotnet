// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Content;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>Checked predictions for disjoint folds, with one contribution per scoring unit.</summary>
/// <remarks>
/// Each fold excludes a set of rows from training. Each scoring unit contributes
/// one joint log prediction. For example, two students can share a fold but have
/// separate scores, each combining all measurements of one student.
/// </remarks>
public sealed class CrossValidationReport : IContentSource
{
    private readonly bool _keepsInputs;

    internal CrossValidationReport(ValidationFold[] attempts, ValidationUnit[] units, bool keepsInputs = false)
    {
        _keepsInputs = keepsInputs;
        Attempts = Array.AsReadOnly(attempts);
        Pointwise = Array.AsReadOnly(units);
        Completed = attempts.Count(a => a.Status != RefitStatus.NotStarted);
        if (attempts.All(a => a.Status == RefitStatus.Succeeded))
        {
            Elpd = PredictiveScore.Total(Array.ConvertAll(units, unit => unit.Elpd!.Value));
        }
    }

    /// <summary>Gets every scheduled fit in order of first occurrence of the fold keys.</summary>
    public IReadOnlyList<ValidationFold> Attempts { get; }
    /// <summary>Gets the joint contributions in order of first occurrence of the unit keys.</summary>
    public IReadOnlyList<ValidationUnit> Pointwise { get; }
    /// <summary>Gets the number of finished attempts, including failures and interruptions.</summary>
    public int Completed { get; }
    /// <summary>Gets whether every fold passed its checks and scored all its units.</summary>
    public bool IsComplete => Elpd.HasValue;
    /// <summary>Gets the total log predictive density, or null if any fold is incomplete.</summary>
    public double? Elpd { get; }
    /// <summary>Gets the exception that the progress callback threw, or null. Its message can include caller data.</summary>
    /// <remarks>It does not affect the attempts. The callback got no more reports. See <see cref="RefitProgress"/>.</remarks>
    public Exception? ProgressFailure { get; internal init; }

    /// <summary>Describes each fold and the sum of its held-out log scores.</summary>
    /// <param name="options">The culture for numbers and the maximum number of attempts to list.</param>
    /// <returns>The folds, any warnings and whether the fits kept the inputs. The total follows only if every fold succeeded.</returns>
    public RichContent ToContent(ContentOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        return AttemptContent.Describe(options, Attempts, attempt => attempt.Status, attempt => attempt.Options, "Cross-validation by fold",
            new("Fold", attempt => attempt.Fold),
            new("Status", attempt => AttemptContent.Status(attempt.Status, attempt.Failure)),
            new("Units", attempt => attempt.Units.Count),
            new("ELPD", FoldScore) { Alignment = CellAlignment.End })
            .WithKeptInputs(_keepsInputs ? Attempts.Count : 0, Attempts.Count, options)
            .WithProgressFailure(ProgressFailure, options)
            .WithTotal(Elpd, options);

        RichText FoldScore(ValidationFold fold)
        {
            if (fold.Status != RefitStatus.Succeeded)
            {
                return RichText.Empty;
            }

            // The total can fit even if the sum for a single fold overflows.
            var sum = new CompensatedSum();
            foreach (var unit in fold.Units)
            {
                sum.Add(unit.Elpd!.Value);
            }

            return double.IsFinite(sum.Value) ? options.Text($"{sum.Value:G8}") : "Out of range";
        }
    }

    /// <summary>Writes the content from <see cref="ToContent"/> as plain text in the invariant culture.</summary>
    /// <returns>The text. Each line ends with <c>\n</c>.</returns>
    public override string ToString() => TextContentWriter.Render(this);
}
