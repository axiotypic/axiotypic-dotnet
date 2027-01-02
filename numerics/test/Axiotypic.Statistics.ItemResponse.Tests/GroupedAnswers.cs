// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.ItemResponse;

/// <summary>Simulated answers from groups of people whose abilities differ.</summary>
/// <param name="Responses">The answers. The people of the first group come first.</param>
/// <param name="Groups">The group of each person.</param>
internal sealed record GroupedAnswers(ItemResponses Responses, IReadOnlyDictionary<string, string> Groups)
{
    /// <summary>Simulates groups.</summary>
    /// <param name="bank">The items.</param>
    /// <param name="seed">The seed of the first group. Each other group adds a million.</param>
    /// <param name="groups">The name of each group, the number of people and their normal curve.</param>
    /// <param name="keep">Decides who gets which item, from the places of the group, the person and the item.</param>
    public static GroupedAnswers Simulate(ItemBank bank, ulong seed, (string Name, int People, double Mean, double Deviation)[] groups,
        Func<int, int, int, bool> keep) =>
        Simulate([.. groups.Select(_ => bank)], seed, groups, keep);

    /// <summary>Simulates groups in which the same items can have different values.</summary>
    /// <param name="banks">The items for each group, with the same names in each.</param>
    /// <param name="seed">The seed of the first group. Each other group adds a million.</param>
    /// <param name="groups">The name of each group, the number of people and their normal curve.</param>
    /// <param name="keep">Decides who gets which item, from the places of the group, the person and the item.</param>
    public static GroupedAnswers Simulate(ItemBank[] banks, ulong seed, (string Name, int People, double Mean, double Deviation)[] groups,
        Func<int, int, int, bool> keep)
    {
        var rows = new AnswerRows();
        var groupOfPerson = new Dictionary<string, string>();
        foreach (var (place, group) in groups.Index())
        {
            var responses = banks[place].WithPrior(AbilityPrior.Normal(group.Mean, group.Deviation)).Simulate(group.People,
                seed + 1_000_000 * (ulong)place, cancellationToken: TestContext.Current.CancellationToken);
            for (var person = 0; person < responses.People.Count; person++)
            {
                var name = $"{group.Name} {person}";
                groupOfPerson.Add(name, group.Name);
                var (items, answers) = responses.GetAnswers(person);
                for (var i = 0; i < items.Length; i++)
                {
                    if (keep(place, person, items.Span[i]))
                    {
                        rows.Add(name, responses.Items[items.Span[i]], answers.Span[i] ? 1 : 0);
                    }
                }
            }
        }

        return new GroupedAnswers(rows.ToResponses(), groupOfPerson);
    }
}
