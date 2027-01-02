// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.InteropServices;
using Axiotypic.DataFrames;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics.ItemResponse;

/// <summary>The answers that people gave to items, with one entry for each person and item.</summary>
/// <remarks>
/// A pair of a person and an item that is not here means that the person was not asked the item. A skipped item is
/// different. If people skip what they find hard, leaving out those rows makes them look more able.
/// </remarks>
public sealed class ItemResponses
{
    private readonly int[] _starts;
    private readonly int[] _items;
    private readonly bool[] _answers;

    private ItemResponses(string[] people, string[] items, int[] starts, int[] itemOfAnswer, bool[] answers,
        double[]? trueAbilities)
    {
        People = ImmutableCollectionsMarshal.AsImmutableArray(people);
        Items = ImmutableCollectionsMarshal.AsImmutableArray(items);
        TrueAbilities = trueAbilities is null ? null : ImmutableCollectionsMarshal.AsImmutableArray(trueAbilities);
        _starts = starts;
        _items = itemOfAnswer;
        _answers = answers;
    }

    /// <summary>Gets the names of the people, in the order in which they first appear.</summary>
    public IReadOnlyList<string> People { get; }

    /// <summary>
    /// Gets the names of the items, in the order in which they first appear. Simulated answers keep the order of the bank.
    /// </summary>
    public IReadOnlyList<string> Items { get; }

    /// <summary>Gets the number of answers.</summary>
    public int Count => _answers.Length;

    /// <summary>
    /// Gets the ability that produced each person's answers, in the order of <see cref="People"/>. Only answers from
    /// <see cref="ItemBank.Simulate"/> have one. It is <see langword="null"/> for all others.
    /// </summary>
    public IReadOnlyList<double>? TrueAbilities { get; }

    /// <summary>Reads answers from three columns with one row for each answer. The rows can be in any order.</summary>
    /// <param name="person">The person who answered. Two names are the same only if every character matches.</param>
    /// <param name="item">The item. Names are compared in the same way.</param>
    /// <param name="answer">1 for a yes or a correct answer, and 0 for a no or a wrong one.</param>
    /// <returns>The answers. They do not keep the columns.</returns>
    /// <exception cref="ArgumentException">
    /// The columns differ in length, a name is missing or empty, an answer is not 0 or 1, or a person has two answers to
    /// one item.
    /// </exception>
    public static ItemResponses Create(
        IReadOnlySeries<string> person, IReadOnlySeries<string> item, IReadOnlySeries<int> answer)
    {
        ArgumentNullException.ThrowIfNull(person);
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(answer);
        var people = person.AsReadOnlySpan();
        var items = item.AsReadOnlySpan();
        var answers = answer.AsReadOnlySpan();
        if (items.Length != people.Length)
        {
            throw new ArgumentException($"There are {people.Length} people and {items.Length} items.", nameof(item));
        }

        if (answers.Length != people.Length)
        {
            throw new ArgumentException($"There are {people.Length} people and {answers.Length} answers.", nameof(answer));
        }

        var personOfRow = GetPlaces(people, nameof(person), out var personNames);
        var itemOfRow = GetPlaces(items, nameof(item), out var itemNames);
        for (var row = 0; row < answers.Length; row++)
        {
            if (answers[row] is not (0 or 1))
            {
                throw new ArgumentException(
                    $"The answer at row {row} is {answers[row]}. Use 1 for a yes and 0 for a no.", nameof(answer));
            }
        }

        // Count the answers of each person, and then place each row. This keeps the order of the rows of one person.
        var starts = new int[personNames.Length + 1];
        foreach (var place in personOfRow)
        {
            starts[place + 1]++;
        }

        for (var i = 1; i < starts.Length; i++)
        {
            starts[i] += starts[i - 1];
        }

        var next = starts.AsSpan(0, personNames.Length).ToArray();
        var rows = new int[answers.Length];
        for (var row = 0; row < rows.Length; row++)
        {
            rows[next[personOfRow[row]]++] = row;
        }

        var sortedItems = new int[rows.Length];
        var sortedAnswers = new bool[rows.Length];
        var lastRow = new int[itemNames.Length];
        Array.Fill(lastRow, -1);
        for (var i = 0; i < rows.Length; i++)
        {
            var row = rows[i];
            var place = itemOfRow[row];
            var earlier = lastRow[place];
            if (earlier >= 0 && personOfRow[earlier] == personOfRow[row])
            {
                throw new ArgumentException(
                    $"Person {MessageText.Describe(people[row])} has two answers to the item " +
                    $"{MessageText.Describe(items[row])}, at rows {earlier} and {row}.", nameof(item));
            }

            lastRow[place] = row;
            sortedItems[i] = place;
            sortedAnswers[i] = answers[row] == 1;
        }

        return new ItemResponses(personNames, itemNames, starts, sortedItems, sortedAnswers, trueAbilities: null);
    }

    /// <summary>Makes a table with one row for each answer, grouped by person.</summary>
    /// <returns>A frame with the columns <c>person</c>, <c>item</c> and <c>answer</c>, where an answer is 0 or 1.</returns>
    public ReadOnlyDataFrame ToDataFrame()
    {
        var people = new string[Count];
        var items = new string[Count];
        var answers = new int[Count];
        for (var person = 0; person < People.Count; person++)
        {
            people.AsSpan(_starts[person].._starts[person + 1]).Fill(People[person]);
        }

        for (var i = 0; i < answers.Length; i++)
        {
            items[i] = Items[_items[i]];
            answers[i] = _answers[i] ? 1 : 0;
        }

        return ReadOnlyDataFrame.Create(
        [
            ReadOnlySeries.Create(people, name: "person"),
            ReadOnlySeries.Create(items, name: "item"),
            ReadOnlySeries.Create(answers, name: "answer"),
        ]);
    }

    /// <summary>Holds a full table, in which each person answered every item in order.</summary>
    internal static ItemResponses CreateFull(string[] people, string[] items, bool[] answers, double[] trueAbilities)
    {
        var starts = new int[people.Length + 1];
        var itemOfAnswer = new int[answers.Length];
        for (var i = 0; i < people.Length; i++)
        {
            starts[i + 1] = starts[i] + items.Length;
        }

        for (var i = 0; i < itemOfAnswer.Length; i++)
        {
            itemOfAnswer[i] = i % items.Length;
        }

        return new ItemResponses(people, items, starts, itemOfAnswer, answers, trueAbilities);
    }

    /// <summary>Keeps the answers of some people, by name. Every item stays, even one without answers.</summary>
    internal ItemResponses KeepPeople(Func<string, bool> isKept)
    {
        int[] kept = [.. Enumerable.Range(0, People.Count).Where(person => isKept(People[person]))];
        var starts = new int[kept.Length + 1];
        for (var i = 0; i < kept.Length; i++)
        {
            starts[i + 1] = starts[i] + _starts[kept[i] + 1] - _starts[kept[i]];
        }

        return new ItemResponses([.. kept.Select(person => People[person])], [.. Items], starts,
            [.. kept.SelectMany(person => _items[_starts[person].._starts[person + 1]])],
            [.. kept.SelectMany(person => _answers[_starts[person].._starts[person + 1]])],
            TrueAbilities is null ? null : [.. kept.Select(person => TrueAbilities[person])]);
    }

    /// <summary>
    /// Keeps some answers of each person, in a given order. Every person stays, but only the items that still have an answer.
    /// </summary>
    /// <remarks>
    /// The items have the order that <see cref="Items"/> describes. So real answers list them as they first appear among the
    /// answers that stay, and simulated ones keep the order of the bank.
    /// </remarks>
    /// <param name="kept">For each person, the places among their own answers.</param>
    internal ItemResponses KeepAnswers(int[][] kept)
    {
        var starts = new int[_starts.Length];
        for (var person = 0; person < kept.Length; person++)
        {
            starts[person + 1] = starts[person] + kept[person].Length;
        }

        var items = new int[starts[^1]];
        var answers = new bool[items.Length];
        for (var person = 0; person < kept.Length; person++)
        {
            for (var i = 0; i < kept[person].Length; i++)
            {
                items[starts[person] + i] = _items[_starts[person] + kept[person][i]];
                answers[starts[person] + i] = _answers[_starts[person] + kept[person][i]];
            }
        }

        int[] used = TrueAbilities is null ? [.. items.Distinct()] : [.. items.Distinct().Order()];
        var places = new int[Items.Count];
        for (var i = 0; i < used.Length; i++)
        {
            places[used[i]] = i;
        }

        for (var i = 0; i < items.Length; i++)
        {
            items[i] = places[items[i]];
        }

        return new ItemResponses([.. People], [.. used.Select(item => Items[item])], starts, items, answers,
            TrueAbilities is null ? null : [.. TrueAbilities]);
    }

    /// <summary>Gets the items that a person answered, as places in <see cref="Items"/>, and the answers.</summary>
    internal (ReadOnlyMemory<int> Items, ReadOnlyMemory<bool> Answers) GetAnswers(int person)
    {
        var range = _starts[person].._starts[person + 1];
        return (_items.AsMemory(range), _answers.AsMemory(range));
    }

    private static int[] GetPlaces(ReadOnlySpan<string> names, string parameter, out string[] distinct)
    {
        var places = new Dictionary<string, int>(StringComparer.Ordinal);
        var result = new int[names.Length];
        for (var row = 0; row < names.Length; row++)
        {
            if (string.IsNullOrEmpty(names[row]))
            {
                throw new ArgumentException($"The name at row {row} is missing or empty.", parameter);
            }

            if (!places.TryGetValue(names[row], out result[row]))
            {
                result[row] = places.Count;
                places.Add(names[row], result[row]);
            }
        }

        distinct = [.. places.OrderBy(entry => entry.Value).Select(entry => entry.Key)];
        return result;
    }
}
