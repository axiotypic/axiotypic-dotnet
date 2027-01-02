// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Bayesian;

public sealed partial class Model
{
    /// <summary>Declares the thresholds between ordered answers. Their values always increase.</summary>
    /// <param name="name">The name of the thresholds.</param>
    /// <param name="labels">
    /// Every possible answer once, from the lowest to the highest. K answers have K − 1 thresholds. The model copies the
    /// list.
    /// </param>
    /// <param name="first">The prior of the first threshold, which separates the lowest answer from the others.</param>
    /// <param name="gaps">
    /// The prior of the distance from each threshold to the next. It must allow only positive values, as
    /// <see cref="HalfNormal"/> does. Each input is one value for all gaps or one for each. With
    /// <see cref="Truncated.ByRow"/>, every gap must have a nonnegative lower bound. Two answers have a single
    /// threshold and no gaps, so you can then omit this prior.
    /// </param>
    /// <param name="groups">
    /// Omit it to share one set of thresholds between all rows. Supply it to give each group its own set, such as one for
    /// each question of a questionnaire. Each input of <paramref name="first"/> is then one value for all groups or one for
    /// each. An input of <paramref name="gaps"/> that has a value for each gap lists all the gaps of the first group, then
    /// those of the next.
    /// </param>
    /// <returns>The thresholds, for an <see cref="OrderedLogistic"/>.</returns>
    /// <remarks>
    /// <para>
    /// The parameters of the model are the first threshold and the gaps, which it names <c>name.first</c> and
    /// <c>name.gaps</c>. Each threshold is the sum of the first one and the gaps before it. The draws hold these sums too,
    /// under <paramref name="name"/>. The density needs no further correction, because adding a gap to the threshold
    /// before it moves values without stretching them.
    /// </para>
    /// <para>
    /// A summary names each threshold after the two answers that it separates, such as <c>never|sometimes</c>. A bar or
    /// backslash inside a label gets a backslash before it. A summary names each gap after the answer between its two
    /// thresholds. A wide gap makes that answer more likely.
    /// </para>
    /// <para>
    /// If a gap is so small that adding it does not change the threshold, a fit rejects the position. A prediction and
    /// <see cref="SamplePrior"/> throw <see cref="ArithmeticException"/>.
    /// </para>
    /// </remarks>
    /// <exception cref="ArgumentNullException">
    /// The labels or the first prior are null, or there are three or more answers and no prior for the gaps.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// The name is blank or in use. There are fewer than two labels, or one is blank or repeated. The prior of the gaps
    /// allows values below zero, or an input of a prior does not fit.
    /// </exception>
    public ThresholdsExpr Thresholds(string name, IReadOnlyList<string> labels, RealDistribution first,
        RealDistribution? gaps = null, GroupIndex? groups = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        var answers = AnswerLabels.Copy(labels, nameof(labels));
        ArgumentNullException.ThrowIfNull(first);
        var firstName = $"{name}.first";
        var gapsName = $"{name}.gaps";
        foreach (var part in (ReadOnlySpan<string>)[name, firstName, gapsName])
        {
            CheckAvailable(part);
        }

        // Check everything before the first declaration, so that an error leaves the model as it was.
        var sets = groups is null ? null : Dimension.ForGroups(groups);
        first.Validate(_owner, sets?.Length ?? 1, nameof(first), sets);
        Dimension? gapDimension = null;
        if (gaps is not null && !HasPositiveGaps(gaps))
        {
            throw new ArgumentException("The gaps need a prior that allows only positive values, such as HalfNormal.", nameof(gaps));
        }

        if (answers.Length > 2)
        {
            if (gaps is null)
            {
                throw new ArgumentNullException(nameof(gaps), "Supply a prior for the gaps between the thresholds.");
            }

            gapDimension = ThresholdNames("gap", answers[1..^1], sets);
            gaps.Validate(_owner, gapDimension.Length, nameof(gaps), gapDimension);
        }

        var values = DeclarePrior(firstName, first, sets, null);
        var steps = gapDimension is null ? null : DeclarePrior(gapsName, gaps!, gapDimension, null);
        if (steps is not null)
        {
            values = new Expr(Operation.Thresholds, checked(values.Length + steps.Length), values, steps);
        }

        // These names are all that a file keeps of the first and the last answer. A backslash marks a bar inside a label, so
        // that two different lists of answers never have the same names.
        var boundaries = new string[answers.Length - 1];
        for (var i = 0; i < boundaries.Length; i++)
        {
            boundaries[i] = $"{Mark(answers[i])}|{Mark(answers[i + 1])}";
        }

        values = Deterministic(name, values, ThresholdNames("threshold", boundaries, sets));
        _outputs[^1] = _outputs[^1] with { IsThresholds = true };
        return new ThresholdsExpr(values, steps, answers, groups);

        static string Mark(string label) =>
            label.Replace(@"\", @"\\", StringComparison.Ordinal).Replace("|", @"\|", StringComparison.Ordinal);
    }

    private static bool HasPositiveGaps(RealDistribution prior) =>
        prior is Truncated { ElementSupports: { } supports }
            ? Array.TrueForAll(supports, support => support.IsPositive)
            : prior.Support.IsPositive;

    // Names every element after its group and its answers. Two groups can have the same text. Their positions then have to do.
    private static Dimension ThresholdNames(string name, string[] names, Dimension? sets)
    {
        if (sets is null)
        {
            return new Dimension(name, names);
        }

        var labeled = Names(set => sets.ElementLabel(set) ?? $"{set}");
        return new Dimension(name, labeled.Distinct(StringComparer.Ordinal).Count() == labeled.Length ? labeled
            : Names(set => $"{set}"));

        string[] Names(Func<int, string> group) =>
            [.. Enumerable.Range(0, sets.Length).SelectMany(set => names.Select(own => $"{group(set)}, {own}"))];
    }
}
