// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Content;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>A LOO score before and after refitting, with every scheduled attempt in original score order.</summary>
/// <remarks>
/// A large importance weight can make an approximate leave-one-out (LOO) score unstable.
/// A refit trains without that unit and evaluates its predictive density directly. Check
/// the individual attempts because an unsuccessful refit leaves the original score in place.
/// </remarks>
public sealed class RefitReport : IContentSource
{
    internal RefitReport(PredictiveScore original, RefitAttempt[] attempts)
    {
        Original = original;
        Attempts = Array.AsReadOnly(attempts);
        Completed = attempts.Count(a => a.Status != RefitStatus.NotStarted);
        var replacements = attempts.Where(a => a.Status == RefitStatus.Succeeded)
            .ToDictionary(a => a.Original.Unit, a => a.Elpd!.Value);
        Score = original.WithCheckedRefits(replacements);
    }

    /// <summary>Gets the unchanged score, including all original warnings.</summary>
    public PredictiveScore Original { get; }
    /// <summary>Gets the score with checked replacements. Unresolved units keep their original estimates and warnings.</summary>
    public PredictiveScore Score { get; }
    /// <summary>Gets one result per warned unit, including any that never started.</summary>
    public IReadOnlyList<RefitAttempt> Attempts { get; }
    /// <summary>Gets the number of finished attempts, including failures and interruptions.</summary>
    public int Completed { get; }
    /// <summary>Gets whether every warned unit has a checked replacement.</summary>
    public bool IsComplete => Score.WarningCount == 0;
    /// <summary>Gets the exception that the progress callback threw, or null. Its message can include caller data.</summary>
    /// <remarks>It does not affect the attempts. The callback got no more reports. See <see cref="RefitProgress"/>.</remarks>
    public Exception? ProgressFailure { get; internal init; }

    /// <summary>Describes the original and replacement scores of the warned units.</summary>
    /// <param name="options">The culture for numbers and the maximum number of attempts to list.</param>
    /// <returns>
    /// The attempts, whether the fits kept the inputs, warnings about unresolved units and the revised total, which retains
    /// their original estimates.
    /// </returns>
    public RichContent ToContent(ContentOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var keys = Original.Target.Groups is null ? Original.Target.Identity?.RowKeys : null;
        var content = AttemptContent.Describe(options, Attempts, attempt => attempt.Status, attempt => attempt.Options,
            options.Text($"Warnings: {Original.WarningCount}. Unresolved: {Score.WarningCount}."),
            new(keys is null ? "Unit" : "Row", attempt => keys is null ? attempt.Original.Unit : keys[attempt.Original.Unit]),
            new("Seed", attempt => attempt.Options.Seed),
            new("Status", attempt => AttemptContent.Status(attempt.Status, attempt.Failure)),
            new("Pareto k", attempt => attempt.Original.ParetoK) { Format = "G4" },
            new("Original", attempt => attempt.Original.Elpd) { Format = "G8" },
            new("Replacement", attempt => attempt.Elpd) { Format = "G8" })
            .WithKeptInputs(Attempts.Count(attempt => attempt.KeepsInputs), Attempts.Count, options)
            .WithProgressFailure(ProgressFailure, options);
        if (!IsComplete)
        {
            content = content.Add(new CalloutBlock(CalloutKind.Warning,
                "The total still includes the original estimates for unresolved units."));
        }

        return content.WithTotal(Score.Elpd, options);
    }

    /// <summary>Writes the content from <see cref="ToContent"/> as plain text in the invariant culture.</summary>
    /// <returns>The text. Each line ends with <c>\n</c>.</returns>
    public override string ToString() => TextContentWriter.Render(this);
}
