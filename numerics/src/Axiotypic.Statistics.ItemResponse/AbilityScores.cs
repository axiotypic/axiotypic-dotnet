// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections;
using System.Collections.Immutable;
using System.Runtime.InteropServices;
using Axiotypic.Content;
using Axiotypic.DataFrames;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics.ItemResponse;

/// <summary>The scores of several people, in the order of the answers they came from.</summary>
public sealed class AbilityScores : IReadOnlyList<AbilityScore>, IContentSource
{
    private readonly ImmutableArray<AbilityScore> _scores;
    private readonly Lazy<Dictionary<string, int>> _places;

    internal AbilityScores(IReadOnlyList<string> people, AbilityScore[] scores, ScoreMethod method)
    {
        People = people;
        Method = method;
        _scores = ImmutableCollectionsMarshal.AsImmutableArray(scores);
        _places = new(() =>
        {
            var places = new Dictionary<string, int>(People.Count, StringComparer.Ordinal);
            for (var i = 0; i < People.Count; i++)
            {
                places.Add(People[i], i);
            }

            return places;
        });
    }

    /// <summary>Gets the names of the people, in the order of the scores.</summary>
    public IReadOnlyList<string> People { get; }

    /// <summary>Gets the method that gave every score.</summary>
    public ScoreMethod Method { get; }

    /// <summary>Gets the number of people.</summary>
    public int Count => _scores.Length;

    /// <summary>Gets the score of the person at a place in <see cref="People"/>.</summary>
    /// <exception cref="ArgumentOutOfRangeException">There is no person at that place.</exception>
    public AbilityScore this[int index]
    {
        get
        {
            ArgumentOutOfRangeException.ThrowIfNegative(index);
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, _scores.Length);

            return _scores[index];
        }
    }

    /// <summary>Gets the score of a person.</summary>
    /// <param name="person">The name, which must match every character.</param>
    /// <exception cref="ArgumentException">There is no score for that person.</exception>
    public AbilityScore this[string person]
    {
        get
        {
            ArgumentNullException.ThrowIfNull(person);

            return _places.Value.TryGetValue(person, out var place)
                ? _scores[place]
                : throw new ArgumentException($"There is no score for {MessageText.Describe(person)}.", nameof(person));
        }
    }

    /// <summary>Returns the scores in order.</summary>
    public IEnumerator<AbilityScore> GetEnumerator() => ((IEnumerable<AbilityScore>)_scores).GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    /// <summary>Makes a table with a row for each person.</summary>
    /// <returns>
    /// A frame with the columns <c>person</c>, <c>score</c>, <c>standardError</c> and <c>answers</c>. The score and its error
    /// are <see cref="double.NaN"/> for a person with no finite score.
    /// </returns>
    public ReadOnlyDataFrame ToDataFrame()
    {
        return ReadOnlyDataFrame.Create(
        [
            ReadOnlySeries.Create(People.ToArray(), name: "person"),
            ReadOnlySeries.Create(_scores.Select(score => score.Value).ToArray(), name: "score"),
            ReadOnlySeries.Create(_scores.Select(score => score.StandardError).ToArray(), name: "standardError"),
            ReadOnlySeries.Create(_scores.Select(score => score.AnswerCount).ToArray(), name: "answers"),
        ]);
    }

    /// <summary>Shows a table with the score, the error and the number of answers of each person.</summary>
    /// <remarks>
    /// <see cref="ContentOptions.MaxRows"/> limits the people shown, and leaves out people from the middle.
    /// </remarks>
    public RichContent ToContent(ContentOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        var (rows, omitted) = ShownRows.Choose(Count, options);
        List<RichText> notes = [$"Score: {Describe(Method)}. The error treats the item values as exact."];
        if (rows.Any(row => !_scores[row].HasValue))
        {
            notes.Add(Method == ScoreMethod.MaximumLikelihood
                ? "A blank score means that every answer was the same, so no finite score fits best."
                : "A blank score means that there is no finite score.");
        }

        return RichContent.Create(new TableBlock(TableBlock.Create(options, rows,
            new ContentColumn<int>("Person", row => People[row]),
            new ContentColumn<int>("Score", row => GetNumber(_scores[row].Value)),
            new ContentColumn<int>("Error", row => GetNumber(_scores[row].StandardError)),
            new ContentColumn<int>("Answers", row => _scores[row].AnswerCount)))
        {
            Notes = [.. notes],
            OmittedRows = omitted,
        });

        static double? GetNumber(double value) => double.IsNaN(value) ? null : value;
    }

    /// <summary>Writes the scores as plain text in the invariant culture with the default display limits.</summary>
    public override string ToString() => TextContentWriter.Render(this);

    private static string Describe(ScoreMethod method) => method switch
    {
        ScoreMethod.PosteriorMean => "mean of the posterior",
        ScoreMethod.PosteriorMode => "most likely value under the prior",
        ScoreMethod.WeightedLikelihood => "weighted likelihood",
        _ => "maximum likelihood",
    };
}
