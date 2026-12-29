// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Content;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>The shared layout of reports that retain unsuccessful attempts.</summary>
internal static class AttemptContent
{
    public static RichContent Describe<T>(ContentOptions options, IReadOnlyList<T> attempts, Func<T, RefitStatus> status,
        RichText title, params ContentColumn<T>[] columns)
    {
        var shown = Math.Min(attempts.Count, options.MaxRows ?? attempts.Count);
        var table = new TableBlock(TableBlock.Create(options, attempts.Take(shown), columns))
        {
            Title = title,
            EmptyText = "No attempts were needed.",
            Omitted = shown < attempts.Count ? new(shown, attempts.Count - shown) : null,
        };

        // Count every unsuccessful attempt, even if the table ends before the first failure.
        var content = RichContent.Create(table);
        foreach (var (state, count) in attempts.Select(status).Where(state => state != RefitStatus.Succeeded).CountBy(state => state))
        {
            content = content.Add(new CalloutBlock(CalloutKind.Warning,
                options.Text($"Incomplete. {state} accounts for {count} of {attempts.Count} attempts.")));
        }

        return content;
    }

    // A failure's message can quote data from the caller.
    public static string Status(RefitStatus status, Exception? failure) =>
        failure is null ? status.ToString() : $"{status} ({failure.GetType().Name})";

    public static RichContent WithTotal(this RichContent content, double? elpd, ContentOptions options) =>
        elpd is { } total ? content.Add(new ParagraphBlock(options.Text($"Total ELPD = {total:G8}."))) : content;
}
