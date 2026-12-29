// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Modeling.Plans;

/// <summary>Counts the rows with each combination of categories, and finds the range of each number in them.</summary>
/// <remarks>Every estimand asks about two profiles, and a plan can have many. This reads the rows once for all of them.</remarks>
internal sealed class RowGroups
{
    // There is one step for each category. It takes the group from the categories before it, and a level, to the next group.
    private readonly List<(PlanCategory Category, Dictionary<(int Group, int Level), int> Next)> _steps = [];
    private readonly List<(PlanNumber Number, (double Minimum, double Maximum)[] Ranges)> _numbers = [];
    private readonly int[] _counts;

    /// <param name="formula">The formula, which gives the order of the inputs.</param>
    /// <param name="rows">The positions of the rows to use.</param>
    /// <param name="levels">The level of each category in every row.</param>
    /// <param name="numbers">Each numeric input in every row, with no missing value.</param>
    public RowGroups(PlanFormula formula, int[] rows, Dictionary<string, int[]> levels, Dictionary<string, double[]> numbers)
    {
        var groups = new int[rows.Length];
        var count = 1;
        foreach (var category in formula.Inputs.OfType<PlanCategory>())
        {
            var values = levels[category.Name];
            var next = new Dictionary<(int Group, int Level), int>();
            for (var i = 0; i < rows.Length; i++)
            {
                var key = (groups[i], values[rows[i]]);
                if (!next.TryGetValue(key, out var group))
                {
                    group = next.Count;
                    next.Add(key, group);
                }

                groups[i] = group;
            }

            count = next.Count;
            _steps.Add((category, next));
        }

        _counts = new int[count];
        foreach (var group in groups)
        {
            _counts[group]++;
        }

        foreach (var number in formula.Inputs.OfType<PlanNumber>())
        {
            var values = numbers[number.Name];
            var ranges = new (double Minimum, double Maximum)[count];
            Array.Fill(ranges, (double.PositiveInfinity, double.NegativeInfinity));
            for (var i = 0; i < rows.Length; i++)
            {
                var value = values[rows[i]];
                ref var range = ref ranges[groups[i]];
                range = (value < range.Minimum ? value : range.Minimum, value > range.Maximum ? value : range.Maximum);
            }

            _numbers.Add((number, ranges));
        }
    }

    /// <summary>Finds the rows with every category of a profile.</summary>
    public ProfileSupport Find(Profile profile)
    {
        var group = 0;
        foreach (var (category, next) in _steps)
        {
            if (!next.TryGetValue((group, category.LevelOf(profile.Find(category.Name)!)), out group))
            {
                return new ProfileSupport(profile, 0, []);
            }
        }

        return new ProfileSupport(profile, _counts[group], _counts[group] == 0 ? [] :
            [.. _numbers.Select(item => new ObservedRange(item.Number.Name, item.Number.ValueOf(profile.Find(item.Number.Name)!),
                item.Ranges[group].Minimum, item.Ranges[group].Maximum))]);
    }
}
