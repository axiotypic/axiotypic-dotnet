// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Content;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>Checked changes to a named posterior mean after leaving out selected rows.</summary>
/// <remarks>
/// For each selected observation, compare the mean from the fit without that observation
/// with the full-data mean. A large change makes the observation worth inspecting.
/// It does not establish that the observation is erroneous.
/// </remarks>
public sealed class InfluenceReport : IContentSource
{
    internal InfluenceReport(InfluenceTarget target, PredictiveScore original, ElementSummary full, RefitAttempt[] attempts)
    {
        Target = target;
        Original = original;
        Full = full;
        Rows = Array.AsReadOnly(Array.ConvertAll(attempts, attempt =>
            new InfluenceRow(target.Observations.RowKeys[attempt.Original.Unit], attempt, full.Mean)));
    }

    /// <summary>Gets the quantity, scale and population requirements.</summary>
    public InfluenceTarget Target { get; }
    /// <summary>Gets the original score and all its warnings, without replacements.</summary>
    public PredictiveScore Original { get; }
    /// <summary>Gets the full-data estimate and its Monte Carlo uncertainty.</summary>
    public ElementSummary Full { get; }
    /// <summary>Gets one result per selected key in request order, including attempts that never started.</summary>
    public IReadOnlyList<InfluenceRow> Rows { get; }
    /// <summary>Gets whether every requested deletion yielded a checked change.</summary>
    public bool IsComplete => Rows.All(row => row.Change.HasValue);
    /// <summary>Gets the exception that the progress callback threw, or null. Its message can include caller data.</summary>
    /// <remarks>It does not affect the attempts. The callback got no more reports. See <see cref="RefitProgress"/>.</remarks>
    public Exception? ProgressFailure { get; internal init; }

    /// <summary>Describes the full estimate and the effect of each attempted deletion.</summary>
    /// <param name="options">The culture for numbers and the maximum number of attempts to list.</param>
    /// <returns>
    /// The full mean, then the mean and change after each deletion, warnings about missing results and whether the fits kept
    /// the inputs.
    /// </returns>
    public RichContent ToContent(ContentOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        return AttemptContent.Describe(options, Rows, row => row.Attempt.Status, row => row.Attempt.Options,
            options.Text($"Full mean of {Target.Name} ({Target.Scale}) = {Full.Mean:G8}"),
            new("Omitted row", row => row.RowKey),
            new("Status", row => AttemptContent.Status(row.Attempt.Status, row.Attempt.Failure)),
            new("mean", row => row.Omitted?.Mean) { Format = "G8" },
            new("Change", row => row.Change) { Format = "G8" })
            .WithKeptInputs(Rows.Count(row => row.Attempt.KeepsInputs), Rows.Count, options)
            .WithProgressFailure(ProgressFailure, options);
    }

    /// <summary>Writes the content from <see cref="ToContent"/> as plain text in the invariant culture.</summary>
    /// <returns>The text. Each line ends with <c>\n</c>.</returns>
    public override string ToString() => TextContentWriter.Render(this);
}
