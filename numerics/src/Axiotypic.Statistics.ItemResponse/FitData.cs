// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.ItemResponse;

/// <summary>The answers that a fit uses, arranged by person and again by item.</summary>
/// <remarks>It leaves out the items that the fit has set aside, and the people who then have no answer.</remarks>
internal sealed class FitData
{
    // Look at the token once for each group of this many people, a power of two.
    private const int PeoplePerCheck = 1 << 12;

    private FitData(int[] personStarts, int[] personItems, bool[] personAnswers,
        int[] itemStarts, int[] itemPeople, bool[] itemAnswers, int[] yesCounts)
    {
        PersonStarts = personStarts;
        PersonItems = personItems;
        PersonAnswers = personAnswers;
        ItemStarts = itemStarts;
        ItemPeople = itemPeople;
        ItemAnswers = itemAnswers;
        YesCounts = yesCounts;
    }

    internal int PersonCount => PersonStarts.Length - 1;

    internal int ItemCount => ItemStarts.Length - 1;

    /// <summary>Where the answers of each person start, with the end of the last one.</summary>
    internal int[] PersonStarts { get; }

    /// <summary>The item of each answer, in increasing order within a person.</summary>
    internal int[] PersonItems { get; }

    internal bool[] PersonAnswers { get; }

    /// <summary>Where the answers to each item start, with the end of the last one.</summary>
    internal int[] ItemStarts { get; }

    /// <summary>The person of each answer, in increasing order within an item.</summary>
    internal int[] ItemPeople { get; }

    internal bool[] ItemAnswers { get; }

    internal int[] YesCounts { get; }

    /// <summary>
    /// Sorts the items into sets that no person links. Two items are linked if a person answered both, or if a chain of such
    /// pairs joins them.
    /// </summary>
    internal LinkedSets LinkItems()
    {
        var sets = new LinkedSets(ItemCount);
        for (var person = 0; person < PersonCount; person++)
        {
            var items = PersonItems.AsSpan(PersonStarts[person]..PersonStarts[person + 1]);
            foreach (var item in items[1..])
            {
                sets.Link(items[0], item);
            }
        }

        return sets;
    }

    /// <summary>Arranges the answers to the items in <paramref name="kept"/>, which are places in increasing order.</summary>
    internal static FitData Create(ItemResponses responses, ReadOnlySpan<int> kept, CancellationToken cancellationToken)
    {
        var placeOf = new int[responses.Items.Count];
        Array.Fill(placeOf, -1);
        for (var item = 0; item < kept.Length; item++)
        {
            placeOf[kept[item]] = item;
        }

        // Go through the people in order, so that the answers to each item are in the order of the people.
        var itemStarts = new int[kept.Length + 1];
        var personStarts = new List<int>(responses.People.Count + 1) { 0 };
        var count = 0;
        for (var person = 0; person < responses.People.Count; person++)
        {
            if (person % PeoplePerCheck == 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
            }

            var before = count;
            foreach (var place in responses.GetAnswers(person).Items.Span)
            {
                if (placeOf[place] is >= 0 and var item)
                {
                    itemStarts[item + 1]++;
                    count++;
                }
            }

            if (count > before)
            {
                personStarts.Add(count);
            }
        }

        for (var item = 0; item < kept.Length; item++)
        {
            itemStarts[item + 1] += itemStarts[item];
        }

        var personItems = new int[count];
        var personAnswers = new bool[count];
        var itemPeople = new int[count];
        var itemAnswers = new bool[count];
        var yesCounts = new int[kept.Length];
        var next = itemStarts.AsSpan(0, kept.Length).ToArray();
        var at = 0;
        var row = 0;
        for (var person = 0; person < responses.People.Count; person++)
        {
            if (person % PeoplePerCheck == 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
            }

            var (places, answers) = responses.GetAnswers(person);
            var start = at;
            for (var i = 0; i < places.Length; i++)
            {
                if (placeOf[places.Span[i]] is >= 0 and var item)
                {
                    personItems[at] = item;
                    personAnswers[at++] = answers.Span[i];
                }
            }

            if (at == start)
            {
                continue;
            }

            // Sorted items let the fit treat people who answered the same items together.
            Array.Sort(personItems, personAnswers, start, at - start);
            for (var i = start; i < at; i++)
            {
                var item = personItems[i];
                itemPeople[next[item]] = row;
                itemAnswers[next[item]++] = personAnswers[i];
                yesCounts[item] += personAnswers[i] ? 1 : 0;
            }

            row++;
        }

        return new FitData([.. personStarts], personItems, personAnswers, itemStarts, itemPeople, itemAnswers, yesCounts);
    }
}
