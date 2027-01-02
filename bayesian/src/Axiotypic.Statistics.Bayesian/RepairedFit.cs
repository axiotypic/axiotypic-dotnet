// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Content;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>The fit that a series of repairs kept, and a record of every fit that it ran.</summary>
/// <remarks>Report the series with the result. Several tries raise the chance that one passes, so the reader needs to know of them.</remarks>
public sealed class RepairedFit : IContentSource
{
    private readonly CoordinateChoice[] _choices;

    internal RepairedFit(Posterior fit, SamplingCheck check, RepairOutcome outcome, RepairAttempt kept, RepairAttempt[] attempts,
        CoordinateChoice[] choices) =>
        (Fit, Check, Outcome, Kept, Attempts, _choices) = (fit, check, outcome, kept, Array.AsReadOnly(attempts), choices);

    /// <summary>Gets the fit that the series kept, in the form of the model.</summary>
    /// <remarks>
    /// Use it only if <see cref="Passed"/> is true. Otherwise it is the fit that came closest, which can help you to find the fault.
    /// Its warm-up record describes the values that the sampler moved, and those can have another form.
    /// </remarks>
    public Posterior Fit { get; }

    /// <summary>Gets the checks of <see cref="Fit"/>.</summary>
    /// <remarks>They pass after <see cref="RepairOutcome.RegionMissed"/> too, so read <see cref="Passed"/> first.</remarks>
    public SamplingCheck Check { get; }

    /// <summary>Gets how the series ended.</summary>
    public RepairOutcome Outcome { get; }

    /// <summary>Gets whether <see cref="Outcome"/> is <see cref="RepairOutcome.Passed"/>.</summary>
    /// <remarks>
    /// A pass cannot establish that the sampler reached every region. All the chains of all the fits can miss the same one. And the
    /// comparison with the earlier fits looks at one quantity at a time, so it can overlook a region that only a combination of values
    /// sets apart.
    /// </remarks>
    public bool Passed => Outcome == RepairOutcome.Passed;

    /// <summary>Gets the record of <see cref="Fit"/>. It is one of the <see cref="Attempts"/>.</summary>
    public RepairAttempt Kept { get; }

    /// <summary>Gets every fit that the series ran, in order.</summary>
    public IReadOnlyList<RepairAttempt> Attempts { get; }

    /// <summary>Describes how the series ended, every fit, and how to declare the last form yourself.</summary>
    /// <param name="options">The culture for numbers, and the most fits to show.</param>
    /// <returns>A paragraph, a table with one row per fit, and what to do next.</returns>
    public RichContent ToContent(ContentOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var number = Attempts.TakeWhile(attempt => attempt != Kept).Count() + 1;
        var result = Outcome switch
        {
            RepairOutcome.Passed when number == 1 => "The first fit passed every check, so nothing changed.",
            RepairOutcome.Passed => options.Text($"Fit {number} passed every check."),
            RepairOutcome.NoChangeLeft => options.Text($"No fit passed, and no allowed change is left that suits the warnings. Fit {number} came closest."),
            RepairOutcome.LimitReached => options.Text($"No fit passed within the limits of the policy. Fit {number} came closest."),
            _ => options.Text($"Fit {number} passed every check, but it never reached a region where an earlier fit had draws."),
        };
        var shown = Math.Min(Attempts.Count, options.MaxRows ?? Attempts.Count);
        var table = new TableBlock(TableBlock.Create<(RepairAttempt Attempt, int Number)>(options,
            Attempts.Take(shown).Select((attempt, i) => (attempt, i + 1)),
            new("Fit", row => row.Number),
            new("Change", row => Describe(row.Attempt)),
            new("Warnings", row => row.Attempt.Failure is { } failure ? $"stopped ({failure.GetType().Name})" : row.Attempt.Warnings.Count == 0 ? "none"
                : string.Join(", ", row.Attempt.Warnings.Select(SamplingFinding.Name))),
            new("Lowest ESS", row => row.Attempt.LowestEffectiveSampleSize) { Format = "F0" },
            new("Leapfrog steps", row => row.Attempt.LeapfrogSteps) { Format = "N0" }))
        {
            Omitted = shown < Attempts.Count ? new(shown, Attempts.Count - shown) : null,
        };
        var content = RichContent.Create(new ParagraphBlock(result), table);
        if (!Passed)
        {
            return content.Add(new CalloutBlock(CalloutKind.Warning, Outcome switch
            {
                RepairOutcome.RegionMissed => "Do not use this fit. The posterior can have separate regions. Compare the chains of the first fit.",
                RepairOutcome.LimitReached => "Do not use this fit. Look for the cause in the first fit before you raise a limit.",
                _ => "Do not use this fit. Look for the cause in the model, such as a prior that is too wide, effects that the data cannot tell apart, or separate regions.",
            }));
        }

        return number == 1 ? content : content.Add(new ParagraphBlock($"To start from this fit next time, {Advise()}."));
    }

    /// <summary>Writes the content from <see cref="ToContent"/> as plain text in the invariant culture.</summary>
    /// <returns>The text. Each line ends with <c>\n</c>.</returns>
    public override string ToString() => TextContentWriter.Render(this);

    /// <summary>Throws an exception that describes the series, unless it ended in a pass.</summary>
    /// <remarks>Use this where a fit that did not pass must stop the work.</remarks>
    /// <exception cref="SamplingCheckException">The series did not end in a pass. The message has the text from <see cref="ToString"/>.</exception>
    public void ThrowIfFailed()
    {
        if (!Passed)
        {
            throw new SamplingCheckException(this);
        }
    }

    private string Describe(RepairAttempt attempt)
    {
        if (attempt.Parent is not { } parent)
        {
            return "none";
        }

        var change = attempt.Change switch
        {
            RepairChange.Coordinates => string.Join(", ", _choices.Where(choice => attempt.Coordinates[choice.Name] != Attempts[parent].Coordinates[choice.Name])
                .Select(choice => $"{choice.Name} as {choice.Describe(attempt.Coordinates[choice.Name])}")),
            _ => DescribeSettings(attempt.Options, attempt.Change),
        };
        return FormattableString.Invariant($"{change} (from fit {parent + 1})");
    }

    private string Advise()
    {
        var first = Attempts[0];
        var forms = _choices.Where(choice => Kept.Coordinates[choice.Name] != first.Coordinates[choice.Name])
            .Select(choice => $"declare {choice.Name} with {choice.Type}.{choice.Describe(Kept.Coordinates[choice.Name])}");
        var settings = ((ReadOnlySpan<(RepairChange Change, bool IsNew)>)[
            (RepairChange.TargetAcceptance, Kept.Options.TargetAcceptance != first.Options.TargetAcceptance),
            (RepairChange.MaxDepth, Kept.Options.MaxDepth != first.Options.MaxDepth),
            (RepairChange.Warmup, Kept.Options.Warmup != first.Options.Warmup && Kept.Options.Draws == first.Options.Draws),
            (RepairChange.Length, Kept.Options.Draws != first.Options.Draws),
        ]).ToArray().Where(setting => setting.IsNew).Select(setting => $"set {DescribeSettings(Kept.Options, setting.Change)}");
        return string.Join(", and ", forms.Concat(settings));
    }

    private static string DescribeSettings(NutsOptions options, RepairChange change) => change switch
    {
        RepairChange.TargetAcceptance => FormattableString.Invariant($"{nameof(NutsOptions.TargetAcceptance)} = {options.TargetAcceptance}"),
        RepairChange.MaxDepth => FormattableString.Invariant($"{nameof(NutsOptions.MaxDepth)} = {options.MaxDepth}"),
        RepairChange.Warmup => FormattableString.Invariant($"{nameof(NutsOptions.Warmup)} = {options.Warmup}"),
        _ => FormattableString.Invariant($"{nameof(NutsOptions.Warmup)} = {options.Warmup} and {nameof(NutsOptions.Draws)} = {options.Draws}"),
    };
}
