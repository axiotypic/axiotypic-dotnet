// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Content;
using Axiotypic.Statistics.Bayesian.Sampling;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>The shared layout of reports that retain unsuccessful attempts.</summary>
internal static class AttemptContent
{
    public static RichContent Describe<T>(ContentOptions options, IReadOnlyList<T> attempts, Func<T, RefitStatus> status,
        Func<T, NutsOptions> settings, RichText title, params ContentColumn<T>[] columns)
    {
        var shown = Math.Min(attempts.Count, options.MaxRows ?? attempts.Count);
        var table = new TableBlock(TableBlock.Create(options, attempts.Take(shown), columns))
        {
            Title = title,
            EmptyText = "No attempts were needed.",
            OmittedRows = shown < attempts.Count ? new(shown, attempts.Count - shown) : null,
        };

        // Count every unsuccessful attempt, even if the table ends before the first failure.
        var content = RichContent.Create(table);
        foreach (var (state, count) in attempts.Select(status).Where(state => state != RefitStatus.Succeeded).CountBy(state => state))
        {
            content = content.Add(new CalloutBlock(CalloutKind.Warning,
                options.Text($"Incomplete. {state} accounts for {count} of {attempts.Count} attempts.")));
        }

        // With these settings every fit fails, whatever its draws are. The status alone does not say what to change.
        NutsOptions[] failed = [.. attempts.Where(attempt => status(attempt) == RefitStatus.CheckFailed).Select(settings)];
        if (failed.Any(item => item.Chains == 1))
        {
            content = content.Add(new CalloutBlock(CalloutKind.Warning,
                "A fit with one chain cannot pass its sampling check, because nothing shows whether a chain from another start would " +
                "agree. Set Chains to at least two."));
        }

        return failed.FirstOrDefault(item => item.IsWarmupTooShortForScales) is not { } brief ? content
            : content.Add(new CalloutBlock(CalloutKind.Warning, options.Text(
                $"A fit with {brief.Warmup} warm-up {(brief.Warmup == 1 ? "step" : "steps")} cannot pass its sampling check, because the sampler needs at least {MassAdaptation.MinimumIterations} to learn a scale for each parameter. Raise Warmup, preferably to its default of 500.")));
    }

    /// <summary>Says that the fits did not calculate the priors and inputs again, if that is so.</summary>
    /// <param name="content">The attempts and any warnings.</param>
    /// <param name="fits">The number of such fits.</param>
    /// <param name="attempts">The number of all attempts.</param>
    /// <param name="options">The culture for the numbers.</param>
    public static RichContent WithKeptInputs(this RichContent content, int fits, int attempts, ContentOptions options)
    {
        if (fits == 0)
        {
            return content;
        }

        var which = fits == attempts ? "Each fit" : options.Text($"{fits} of {attempts} fits");
        return content.Add(new ParagraphBlock(which + " kept the priors and inputs of the full model and left out only the " +
            "likelihood of its held-out rows. If a prior or an input was calculated from the responses, the fit still uses " +
            "the held-out responses."));
    }

    /// <summary>Says that the progress callback threw, so that nobody takes this for a failed fit.</summary>
    /// <param name="content">The attempts and any warnings.</param>
    /// <param name="failure">What the callback threw, or null.</param>
    /// <param name="options">The culture for the text.</param>
    public static RichContent WithProgressFailure(this RichContent content, Exception? failure, ContentOptions options) =>
        failure is null ? content : content.Add(new CalloutBlock(CalloutKind.Note,
            options.Text($"The progress callback threw {failure.GetType().Name} and got no more reports. This changed no result.")));

    // A failure's message can quote data from the caller.
    public static string Status(RefitStatus status, Exception? failure) =>
        failure is null ? status.ToString() : $"{status} ({failure.GetType().Name})";

    public static RichContent WithTotal(this RichContent content, double? elpd, ContentOptions options) =>
        elpd is { } total ? content.Add(new ParagraphBlock(options.Text($"Total ELPD = {total:G8}."))) : content;
}
