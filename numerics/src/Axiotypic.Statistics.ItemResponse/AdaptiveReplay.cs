// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using Axiotypic.Content;

namespace Axiotypic.Statistics.ItemResponse;

/// <summary>What a short test would have asked people who already answered, and how its scores compare.</summary>
/// <remarks>
/// A replay helps to choose the rules for stopping. It does not show that the short test works. For that, let some people answer
/// both forms.
/// </remarks>
public sealed class AdaptiveReplay : IContentSource
{
    // The posterior is the same for people whose answers say the same, but the sums that give its mean are rounded in another
    // order. In trials with up to 680 items and discriminations up to 100, such scores differed by less than 2e-11 of their error.
    private const double Rounding = 1e-9;

    private readonly ImmutableArray<string> _unusedItems;

    internal AdaptiveReplay(ItemBank bank, ItemResponses full, ItemResponses asked, bool[] isCandidate, AbilityScore[] scores,
        AbilityScore[] fullScores)
    {
        UsedAnswers = asked;
        Scores = new AbilityScores(full.People, scores, ScoreMethod.PosteriorMean);
        FullScores = new AbilityScores(full.People, fullScores, ScoreMethod.PosteriorMean);
        MeanLength = asked.Count / (double)scores.Length;
        Correlation = AreEqual(fullScores) ? double.NaN : Correlate(scores, [.. fullScores.Select(score => score.Value)]);
        TrueCorrelation = full.TrueAbilities is { } truth ? Correlate(scores, [.. truth]) : null;

        // An item that nobody answered, or that was excluded, had no chance of being used.
        var hadChance = FindUsed(bank, full);
        var isUsed = FindUsed(bank, asked);
        _unusedItems =
        [
            .. bank.Items.Where(item => hadChance[item.Place] && isCandidate[item.Place] && !isUsed[item.Place])
                .Select(item => item.Name),
        ];
    }

    /// <summary>Gets the scores of the short test, in the order of the people in the answers.</summary>
    public AbilityScores Scores { get; }

    /// <summary>Gets the scores from all of each person's answers, in the same order.</summary>
    public AbilityScores FullScores { get; }

    /// <summary>
    /// Gets the answers that the short test used. Those of one person are in the order in which the test asked for them. An item
    /// that the test asked nobody is not in <see cref="ItemResponses.Items"/>.
    /// </summary>
    public ItemResponses UsedAnswers { get; }

    /// <summary>
    /// Gets the Pearson correlation of <see cref="Scores"/> with <see cref="FullScores"/>. It is NaN if there are fewer than two
    /// people, or if everyone has the same score in either list. Scores that differ only by rounding count as the same.
    /// </summary>
    /// <remarks>
    /// The two scores share answers, so this looks better than it should. <see cref="TrueCorrelation"/> does not have that
    /// problem.
    /// </remarks>
    public double Correlation { get; }

    /// <summary>
    /// Gets the Pearson correlation of <see cref="Scores"/> with the ability that produced the answers. It is
    /// <see langword="null"/> unless the answers come from <see cref="ItemBank.Simulate"/>. It is NaN if there are fewer than two
    /// people, or if everyone has the same score. Scores that differ only by rounding count as the same.
    /// </summary>
    /// <remarks>Simulated people follow the model exactly, so real people are likely to do worse.</remarks>
    public double? TrueCorrelation { get; }

    /// <summary>Gets the mean number of items that the short test asked.</summary>
    public double MeanLength { get; }

    /// <summary>
    /// Gets how many items the short test asked nobody. It counts only the items that at least one person answered and that were
    /// not excluded.
    /// </summary>
    public int NeverUsed => _unusedItems.Length;

    /// <summary>Gets the names of the items that <see cref="NeverUsed"/> counts, in the order of the bank.</summary>
    public IReadOnlyList<string> UnusedItems => _unusedItems;

    /// <summary>Shows a table with the results for everyone together.</summary>
    public RichContent ToContent(ContentOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        List<(string Name, object? Value)> rows =
        [
            ("People", Scores.Count),
            ("Mean number of items", Math.Round(MeanLength, 1)),
            ("Items never used", NeverUsed),
            ("Correlation with the full score", GetNumber(Correlation)),
        ];
        List<RichText> notes = ["The short score and the full score share answers, so their correlation looks better than it should."];
        if (TrueCorrelation is { } correlation)
        {
            rows.Add(("Correlation with the true ability", GetNumber(correlation)));
        }

        return RichContent.Create(new TableBlock(TableBlock.Create(options, rows,
            new ContentColumn<(string Name, object? Value)>("Result", row => row.Name),
            new ContentColumn<(string Name, object? Value)>("Value", row => row.Value)))
        {
            Notes = [.. notes],
        });

        static object? GetNumber(double value) => double.IsNaN(value) ? null : Math.Round(value, 3);
    }

    /// <summary>Writes the table as plain text in the invariant culture with the default display limits.</summary>
    public override string ToString() => TextContentWriter.Render(this);

    private static double Correlate(AbilityScore[] scores, double[] others) =>
        AreEqual(scores) ? double.NaN : Stats.PearsonCorrelation<double>([.. scores.Select(score => score.Value)], others);

    /// <summary>Gets whether the scores differ by no more than rounding. Fewer than two scores are always equal.</summary>
    private static bool AreEqual(AbilityScore[] scores) => scores.Length < 2
        || scores.Max(score => score.Value) - scores.Min(score => score.Value) <= Rounding * scores.Max(score => score.StandardError);

    private static bool[] FindUsed(ItemBank bank, ItemResponses responses)
    {
        var items = bank.FindItems(responses);
        var isUsed = new bool[bank.Items.Count];
        for (var person = 0; person < responses.People.Count; person++)
        {
            foreach (var place in responses.GetAnswers(person).Items.Span)
            {
                isUsed[items[place].Place] = true;
            }
        }

        return isUsed;
    }
}
