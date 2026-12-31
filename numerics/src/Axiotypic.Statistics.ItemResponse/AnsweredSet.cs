// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.ItemResponse;

/// <summary>People who answered the same items, and whose ability has the same curve.</summary>
internal readonly record struct AnsweredSet(int[] Items, int Curve, int People)
{
    /// <summary>Counts the people with few answers by their items and their curve of ability.</summary>
    internal static List<AnsweredSet> Find(FitData data)
    {
        var places = new Dictionary<string, int>(StringComparer.Ordinal);
        var sets = new List<AnsweredSet>();
        for (var person = 0; person < data.PersonCount; person++)
        {
            if (!JointInformation.IsShort(data, person))
            {
                continue;
            }

            var items = data.PersonItems[data.PersonStarts[person]..data.PersonStarts[person + 1]];
            Array.Sort(items);
            var key = string.Join(' ', items) + "/" + data.Groups[person];
            if (!places.TryGetValue(key, out var place))
            {
                place = sets.Count;
                places.Add(key, place);
                sets.Add(new AnsweredSet(items, data.Groups[person], 0));
            }

            sets[place] = sets[place] with { People = sets[place].People + 1 };
        }

        return sets;
    }
}
