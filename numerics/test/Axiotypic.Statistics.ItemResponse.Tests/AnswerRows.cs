// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;

namespace Axiotypic.Statistics.ItemResponse;

/// <summary>Collects answers one at a time, for tests that change or join sets of answers.</summary>
internal sealed class AnswerRows
{
    private readonly List<string> _people = [];
    private readonly List<string> _items = [];
    private readonly List<int> _answers = [];

    /// <summary>Reads a text for each person with a 1, a 0 or a full stop for each item. A full stop means not asked.</summary>
    public static AnswerRows Read(IEnumerable<string> people)
    {
        var rows = new AnswerRows();
        foreach (var (i, answers) in people.Index())
        {
            for (var item = 0; item < answers.Length; item++)
            {
                if (answers[item] != '.')
                {
                    rows.Add($"person {i}", $"item {item}", answers[item] - '0');
                }
            }
        }

        return rows;
    }

    public AnswerRows Add(string person, string item, int answer)
    {
        _people.Add(person);
        _items.Add(item);
        _answers.Add(answer);
        return this;
    }

    /// <summary>Adds the answers for which <paramref name="keep"/> is true. It takes the places of the person and the item.</summary>
    public AnswerRows Add(ItemResponses responses, Func<int, int, bool>? keep = null)
    {
        for (var person = 0; person < responses.People.Count; person++)
        {
            var (items, answers) = responses.GetAnswers(person);
            for (var i = 0; i < items.Length; i++)
            {
                var item = items.Span[i];
                if (keep?.Invoke(person, item) ?? true)
                {
                    Add(responses.People[person], responses.Items[item], answers.Span[i] ? 1 : 0);
                }
            }
        }

        return this;
    }

    public ItemResponses ToResponses() => ItemResponses.Create(
        Series.Create(_people.ToArray()), Series.Create(_items.ToArray()), Series.Create(_answers.ToArray()));
}
