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
        int[] itemStarts, int[] itemPeople, bool[] itemAnswers, int[] yesCounts, int[] groups, int[] groupCounts)
    {
        PersonStarts = personStarts;
        PersonItems = personItems;
        PersonAnswers = personAnswers;
        ItemStarts = itemStarts;
        ItemPeople = itemPeople;
        ItemAnswers = itemAnswers;
        YesCounts = yesCounts;
        Groups = groups;
        GroupCounts = groupCounts;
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

    /// <summary>The group of each person. Without groups, everyone is in group 0.</summary>
    internal int[] Groups { get; }

    /// <summary>The number of people in each group. It is 0 if none of them answered any of the items.</summary>
    internal int[] GroupCounts { get; }

    internal int GetAnswerCount(int item) => ItemStarts[item + 1] - ItemStarts[item];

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

    /// <summary>
    /// Checks whether items link all the groups. Two groups are linked if both answered an item, or if a chain of such pairs
    /// joins them.
    /// </summary>
    /// <param name="unlinked">
    /// The first group without answers or, if there is none, the smallest group that is linked to no other. It is −1 if all
    /// groups are linked, and also if each of them is linked to some of the others.
    /// </param>
    internal bool AreGroupsLinked(out int unlinked)
    {
        unlinked = Array.IndexOf(GroupCounts, 0);
        if (unlinked >= 0 || GroupCounts.Length == 1)
        {
            return unlinked < 0;
        }

        var sets = new LinkedSets(GroupCounts.Length);
        for (var item = 0; item < ItemCount; item++)
        {
            foreach (var person in ItemPeople.AsSpan(ItemStarts[item]..ItemStarts[item + 1]))
            {
                sets.Link(Groups[ItemPeople[ItemStarts[item]]], Groups[person]);
            }
        }

        var sizes = new int[GroupCounts.Length];
        for (var group = 0; group < sizes.Length; group++)
        {
            sizes[sets.Find(group)]++;
        }

        for (var group = 0; group < sizes.Length; group++)
        {
            if (sizes[sets.Find(group)] == 1 && (unlinked < 0 || GroupCounts[group] < GroupCounts[unlinked]))
            {
                unlinked = group;
            }
        }

        return sets.Count == 1;
    }

    /// <summary>Arranges the answers to the items in <paramref name="kept"/>, with everyone in one group.</summary>
    internal static FitData Create(ItemResponses responses, ReadOnlySpan<int> kept, CancellationToken cancellationToken) =>
        Create(responses, kept, groups: null, groupCount: 1, cancellationToken);

    /// <summary>Arranges the answers to some of the items.</summary>
    /// <param name="responses">The answers.</param>
    /// <param name="kept">The places of the items, in increasing order.</param>
    /// <param name="groups">The group of each person, or null if everyone is in one group.</param>
    /// <param name="groupCount">The number of groups.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    internal static FitData Create(ItemResponses responses, ReadOnlySpan<int> kept, int[]? groups, int groupCount,
        CancellationToken cancellationToken)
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
        var personGroups = new List<int>(responses.People.Count);
        var groupCounts = new int[groupCount];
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
                personGroups.Add(groups?[person] ?? 0);
                groupCounts[personGroups[^1]]++;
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

        return new FitData([.. personStarts], personItems, personAnswers, itemStarts, itemPeople, itemAnswers, yesCounts,
            [.. personGroups], groupCounts);
    }

    /// <summary>Arranges the same answers under other items, so that an item can have a place of its own in each group.</summary>
    /// <param name="places">
    /// For each group, the new place of each item, or −1 to leave out the answers of that group to it.
    /// </param>
    /// <param name="itemCount">The number of new places.</param>
    internal FitData Rearrange(int[][] places, int itemCount)
    {
        var personStarts = new List<int>(PersonCount + 1) { 0 };
        var personGroups = new List<int>(PersonCount);
        var groupCounts = new int[GroupCounts.Length];
        var personItems = new int[PersonItems.Length];
        var personAnswers = new bool[PersonItems.Length];
        var itemStarts = new int[itemCount + 1];
        var yesCounts = new int[itemCount];
        var at = 0;
        for (var person = 0; person < PersonCount; person++)
        {
            var start = at;
            for (var i = PersonStarts[person]; i < PersonStarts[person + 1]; i++)
            {
                if (places[Groups[person]][PersonItems[i]] is >= 0 and var item)
                {
                    personItems[at] = item;
                    personAnswers[at++] = PersonAnswers[i];
                    itemStarts[item + 1]++;
                    yesCounts[item] += PersonAnswers[i] ? 1 : 0;
                }
            }

            if (at > start)
            {
                Array.Sort(personItems, personAnswers, start, at - start);
                personStarts.Add(at);
                personGroups.Add(Groups[person]);
                groupCounts[Groups[person]]++;
            }
        }

        for (var item = 0; item < itemCount; item++)
        {
            itemStarts[item + 1] += itemStarts[item];
        }

        var itemPeople = new int[at];
        var itemAnswers = new bool[at];
        var next = itemStarts.AsSpan(0, itemCount).ToArray();
        for (var person = 0; person < personGroups.Count; person++)
        {
            for (var i = personStarts[person]; i < personStarts[person + 1]; i++)
            {
                var item = personItems[i];
                itemPeople[next[item]] = person;
                itemAnswers[next[item]++] = personAnswers[i];
            }
        }

        return new FitData([.. personStarts], personItems[..at], personAnswers[..at], itemStarts, itemPeople, itemAnswers,
            yesCounts, [.. personGroups], groupCounts);
    }
}
