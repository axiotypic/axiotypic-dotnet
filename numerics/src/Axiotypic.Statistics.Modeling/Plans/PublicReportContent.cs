// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Content;

namespace Axiotypic.Statistics.Modeling.Plans;

/// <summary>Shows a <see cref="PublicReport"/>. Everything in its file must also be here, so that its authors see what they publish.</summary>
internal static class PublicReportContent
{
    /// <summary>Gets the general description of an issue, which quotes nothing from the study.</summary>
    /// <remarks>A record can have only the issues that let a study be bound to its plan. A file can name another one before its reader
    /// refuses that.</remarks>
    public static string Describe(RunIssueCode code) => code switch
    {
        RunIssueCode.TransformLearned =>
            "The center or the divisor of this input comes from the study, so a coefficient can have another meaning in another study.",
        RunIssueCode.OutsideObservedRange => "The question needs a value that the study did not observe, so the answer is an extrapolation.",
        RunIssueCode.PlanChanged => "The plan differs from that of the earlier run.",
        RunIssueCode.SuspectedReuse => "The study has the same counts as the earlier one. It can be a copy, or the counts can be equal by chance.",
        RunIssueCode.ReuseNotChecked => "The check can miss a copy of the earlier study, such as one with other keys or another order.",
        RunIssueCode.StreamOverlap => "The method would draw some of the same random numbers as a method of the earlier run.",
        RunIssueCode.StreamIdentityUnknown => "Nobody can tell whether the method would draw some of the random numbers of the earlier run.",
        _ => "The record has an issue of this kind.",
    };

    public static RichContent Create(PublicReport report, ContentOptions options)
    {
        var disclosure = report.Disclosure;
        var registration = disclosure.Registration is { } place ? $"It was registered at {place}." : "The authors name no registration.";
        var content = RichContent.Create(
            new HeadingBlock(1, options.Text($"Report on the study '{report.StudyId}'")),
            new ParagraphBlock(options.Text(
                $"Version of the data: '{report.Revision}'. {report.RowCount} rows. Status: {report.Status}. {KindText(disclosure.Kind)}")),
            new ParagraphBlock(options.Text($"The plan is '{report.Plan.Id}'. {registration}")));
        if (report.IsReplay)
        {
            content = content.Add(new ParagraphBlock("This run repeats an earlier one on the same rows. It is not new evidence."));
        }

        content = content.Add(new ParagraphBlock(options.Text($"{AttemptText(report)}")));
        content = AddResults(content, report, options);
        content = AddPlan(content, report, options);
        if (report.Attempts.Count > 1)
        {
            content = AddAttempts(content, report.Attempts, options);
        }

        if (report.Parent is { } parent)
        {
            content = AddParent(content, report.Plan, parent, options);
        }

        content = content.Add(new HeadingBlock(2, "What this report leaves out"),
            PlanContent.Table<WithheldItem>(options, report.Withheld, report.Withheld.Count, new("Left out", item => item.Part),
                new("Method", item => item.MethodId), new("What you cannot check", item => item.Message)),
            new HeadingBlock(2, "How to check this report"),
            new ListBlock(ListKind.Bulleted, options.Text($"Code: {disclosure.Code}"), options.Text($"Data: {disclosure.DataAccess}"),
                options.Text($"Seed: {report.Seed}"), options.Text($"Program: {report.Environment.ToString()}")));
        return disclosure.Remarks.Count == 0 ? content
            : content.Add(new HeadingBlock(2, "Remarks from the authors"),
                new ListBlock(ListKind.Bulleted, [.. disclosure.Remarks.Select(remark => options.Text($"{remark}"))]));
    }

    /// <summary>Says near the top how many analyses there were, so that nobody takes one of several for the only one.</summary>
    private static string AttemptText(PublicReport report)
    {
        if (report.Attempt is not { } attempt)
        {
            return "The report comes from one record, which cannot say whether the authors analyzed the study again.";
        }

        var count = report.Attempts.Count;
        return count == 1 ? "The authors list no other analysis of this study."
            : FormattableString.Invariant($"This is attempt {attempt.Number} of {count} at the same rows. ") +
                (attempt.Earlier is null ? "It is the first run of the study."
                    : "It is a later analysis of the data of the first run, so it is not independent evidence.") +
                (attempt.ReplicatedStudyId is null && report.Attempts[0].ReplicatedStudyId is { } study
                    ? $" The first run replicates the study '{study}', and a report about that run says more." +
                        (report.Attempts[0].ReuseIssue is { } reuse ? $" It has the issue {reuse}. {Describe(reuse)}" : "") : "");
    }

    private static string KindText(AnalysisKind kind) => kind == AnalysisKind.Planned
        ? "The authors say that they planned the analysis before anyone saw an outcome."
        : "The analysis is exploratory. The authors do not say that they planned it before anyone saw an outcome.";

    private static string Describe(EstimateKind kind) => kind == EstimateKind.PosteriorMean
        ? "PosteriorMean: the average of the quantity under its posterior distribution. The interval is a credible interval. " +
          "It has the stated share of the posterior probability, given the data, the model and the prior."
        : "MaximumLikelihood: the value for which the data are most likely. The interval is a confidence interval. " +
          "Its method is meant to cover the true value in about the stated share of repeated studies, if the model is right.";

    private static RichContent AddResults(RichContent content, PublicReport report, ContentOptions options)
    {
        var plan = report.Plan;
        var digits = report.Disclosure.SignificantDigits == Disclosure.AllDigits ? "Every number has all of its digits."
            : FormattableString.Invariant($"The report rounds each number from a method to {report.Disclosure.SignificantDigits} significant digits.");
        content = content.Add(new HeadingBlock(2, "Results"),
            new ParagraphBlock(options.Text(
                $"Each estimate is the log odds of the first profile minus the log odds of the second. Zero means equal odds. {digits}")),
            PlanContent.Table<(MethodOutcome Outcome, string Id, ReportedEffect? Effect)>(options, Effects(),
                plan.Methods.Sum(method => (long)method.EstimandIds.Count),
                new("Method", row => row.Outcome.MethodId), new("Estimand", row => row.Id), new("Status", row => row.Outcome.Status),
                new("Estimate", row => row.Effect?.Estimate), new("Lower", row => row.Effect?.Lower), new("Upper", row => row.Effect?.Upper),
                new("Level", row => row.Effect?.Level), new("Meaning", row => row.Effect?.Kind), new("Reason", row => row.Outcome.Reason)));
        var kinds = report.Outcomes.SelectMany(outcome => outcome.Effects).Select(effect => effect.Kind).Distinct().Order().ToArray();
        if (kinds.Length > 0)
        {
            content = content.Add(new ListBlock(ListKind.Bulleted, [.. kinds.Select(kind => RichText.FromString(Describe(kind)))]));
        }

        var values = report.Outcomes.SelectMany(outcome =>
            outcome.Details.Items.Select(item => (outcome.MethodId, Id: (string?)null, item)).Concat(outcome.Effects.SelectMany(effect =>
                effect.Details.Items.Select(item => (outcome.MethodId, Id: (string?)effect.EstimandId, item))))).ToArray();
        if (values.Length > 0)
        {
            content = content.Add(new HeadingBlock(3, "Other values from the methods"),
                PlanContent.Table<(string Method, string? Id, KeyValuePair<string, object> Item)>(options, values, values.Length,
                    new("Method", row => row.Method), new("Estimand", row => row.Id), new("Name", row => row.Item.Key),
                    new("Value", row => row.Item.Value)));
        }

        return report.Notes.Count == 0 ? content : content.Add(new HeadingBlock(3, "Issues"),
            PlanContent.Table<RunIssue>(options, report.Notes, report.Notes.Count, new("Issue", note => note.Code),
                new("Column", note => note.Column), new("Estimand", note => note.EstimandId), new("Method", note => note.MethodId),
                new("Description", note => note.Message)));

        // Both lists follow the plan, even for a method that never ran and has no effects.
        IEnumerable<(MethodOutcome, string, ReportedEffect?)> Effects() => report.Outcomes.SelectMany((outcome, position) =>
            plan.Methods[position].EstimandIds.Select((id, index) =>
                (outcome, id, outcome.Status == MethodStatus.Succeeded ? outcome.Effects[index] : null)));
    }

    private static RichContent AddPlan(RichContent content, PublicReport report, ContentOptions options)
    {
        var plan = report.Plan;
        var formula = plan.Description;
        content = content.Add(new HeadingBlock(2, "Plan"));
        if (plan.Estimands.Count > 0)
        {
            content = content.Add(new HeadingBlock(3, "Quantities to estimate"),
                PlanContent.Table<Estimand>(options, plan.Estimands, plan.Estimands.Count, new("Estimand", item => item.Id),
                    new("Quantity", _ => "Log odds ratio"), new("First profile", item => item.First.ToString()),
                    new("Second profile", item => item.Second.ToString()),
                    new("Can extrapolate", item => item.AllowsExtrapolation ? "Yes" : "No")));
        }

        if (plan.Population is { } population)
        {
            var place = population.AllowsExtrapolation ? "can lie outside" : "must lie within";
            content = content.Add(new HeadingBlock(3, "Reference population"),
                new ParagraphBlock(options.Text(
                    $"The plan also asks for '{population.Id}' in '{population.Unit}', of the kind {population.Prediction}. ") + options.Text(
                    $"Source of the population: {population.Source}. It {place} the values that the study observed. ") +
                    "A record has no answer for a population, so this report has none."),
                PlanContent.Table<PopulationCell>(options, population.Cells, population.Cells.Count, new("Profile", cell => cell.Profile.ToString()),
                    new("Trials", cell => cell.Trials), new("Group", cell => cell.Group)));
        }

        var terms = formula.Terms.Select(term => PlanText.Show(term.Left) + (term.Right is null ? "" : $" by {PlanText.Show(term.Right)}"));
        var (successes, trials) = (formula.Response.Successes, formula.Response.Trials);
        content = content.Add(new HeadingBlock(3, "Model"),
            new ParagraphBlock(options.Text(
                $"The model is binomial with a logit link. Each row has '{successes.Name}' ({successes.SavedType.Name}) successes ") + options.Text(
                $"out of '{trials.Name}' ({trials.SavedType.Name}) trials. ") + options.Text(
                $"Terms: {string.Join(", ", formula.HasIntercept ? terms.Prepend("intercept") : terms)}.")),
            PlanContent.Table<PlanInput>(options, formula.Inputs, formula.Inputs.Count, new("Input", input => input.Name),
                new("Unit", input => plan.Units.GetValueOrDefault(input.Name)), new("Description", input => input.Describe())));

        var sample = plan.Sample!;
        var planned = sample.GroupColumn is null ? "The plan has no grid."
            : $"The study has one row for each pair of '{sample.GroupColumn}' and '{sample.ValueColumn}' in a grid, " +
              $"with the same number of trials in '{sample.TrialsColumn}'.";
        content = content.Add(new HeadingBlock(3, "Rows"),
            new ParagraphBlock(options.Text(
                $"Each row has a key of its own in '{sample.KeyColumn}', and a value in every column that the model uses. {planned}")));
        if (report.ExpectedGrid is { } grid)
        {
            content = content.Add(PlanContent.Table<(string, string)>(options,
                [("Groups", string.Join(", ", grid.Groups.Select(PlanText.Show))), ("Values", string.Join(", ", grid.Values.Select(PlanText.Show))),
                    ("Trials per cell", PlanText.Show(grid.TrialsPerCell))], 3,
                new("Grid", row => row.Item1), new("Planned", row => row.Item2)));
        }

        content = content.Add(new HeadingBlock(3, "Methods"), PlanContent.Table<MethodSpec>(options, plan.Methods, plan.Methods.Count,
            new("Method", method => method.Id), new("Kind", method => method.Kind), new("Version", method => method.Version),
            new("Settings", method => method.Settings.ToString()),
            new("Random numbers", method => method.Streams is { } streams ? $"{streams.Operation}, {PlanText.Show(streams.Count)} streams"
                : method.IsRandomized ? "Unknown streams" : "None")));
        var own = plan.Methods.Where(method => method.Code is not null).ToArray();
        return own.Length == 0 ? content : content.Add(
            new ParagraphBlock("The authors name the code of the methods below. To repeat one, start its entry point in that version. " +
                "Nothing here shows that the run used it."),
            PlanContent.Table<MethodSpec>(options, own, own.Length, new("Method", method => method.Id), new("Source", method => method.Code!.Source),
                new("Version", method => method.Code!.Revision), new("Entry point", method => method.Code!.EntryPoint)));
    }

    private static RichContent AddAttempts(RichContent content, IReadOnlyList<PublicAttempt> attempts, ContentOptions options)
    {
        content = content.Add(new HeadingBlock(2, "Every attempt at this study"),
            new ParagraphBlock("The authors gave this list. Nobody can tell from this report whether they left out an attempt."),
            PlanContent.Table<PublicAttempt>(options, attempts, attempts.Count,
                new("Attempt", attempt => attempt.Number), new("Follows", attempt => attempt.Earlier?.Number), new("Plan", attempt => attempt.Plan.Id),
                new("Seed", attempt => attempt.Seed), new("Kind", attempt => attempt.Kind is { } kind ? kind.ToString() : "First run"),
                new("Status", attempt => attempt.Status), new("Reason", attempt => attempt.Reason)));
        var changes = attempts.SelectMany(attempt => attempt.PlanDifferences.Select(difference => (attempt.Number, difference))).ToArray();
        return content.Add(new HeadingBlock(3, "What each attempt changed in the plan"), changes.Length == 0
            ? new ParagraphBlock("Every attempt has the same plan.")
            : PlanContent.Table<(int Number, PlanDifference Item)>(options, changes, changes.Length, new("Attempt", row => row.Number),
                new("Part", row => row.Item.Part), new("Name", row => row.Item.Name), new("Place", row => row.Item.Field),
                new("In the attempt that it follows", row => row.Item.Earlier), new("In this attempt", row => row.Item.Later)));
    }

    private static RichContent AddParent(RichContent content, AnalysisPlan plan, PublicParentRun parent, ContentOptions options)
    {
        var started = parent.StartedMethodIds.Count == 0 ? "none" : string.Join(", ", parent.StartedMethodIds.Select(PlanText.Show));
        content = content.Add(new HeadingBlock(2, "Earlier run"),
            new ParagraphBlock(options.Text($"The study replicates '{parent.StudyId}', version '{parent.Revision}' of its data. ") +
                options.Text($"The earlier run had the seed {parent.Seed}. Methods that started: {started}.")));
        if (parent.Evidence is { } evidence)
        {
            content = content.Add(new ParagraphBlock(options.Text($"Why the two studies are independent: {evidence}")));
        }

        if (parent.PlanChangeKind is not { } kind)
        {
            return content.Add(new ParagraphBlock("Both runs have the same plan."));
        }

        var differences = PlanDifference.Find(parent.Plan, plan);
        content = content.Add(new HeadingBlock(3, "Changes to the plan"),
            new ParagraphBlock(kind == PlanChangeKind.PlannedAmendment
                ? "The authors say that they decided on the change before anyone saw an outcome of this study."
                : "The change was decided after someone saw an outcome of this study, or nobody can say when it was."));
        if (parent.PlanChangeReason is { } reason)
        {
            content = content.Add(new ParagraphBlock(options.Text($"Reason: {reason}")));
        }

        return content.Add(PlanContent.Table<PlanDifference>(options, differences, differences.Count, new("Part", item => item.Part),
            new("Name", item => item.Name), new("Place", item => item.Field), new("Earlier plan", item => item.Earlier),
            new("This plan", item => item.Later)));
    }
}
