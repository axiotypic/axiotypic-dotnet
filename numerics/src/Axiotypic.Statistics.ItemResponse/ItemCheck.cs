// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Globalization;

namespace Axiotypic.Statistics.ItemResponse;

/// <summary>How well the curve of one item describes the answers to it.</summary>
/// <remarks>
/// Look at the size first, and then at the p-value. With thousands of people a gap can be too small to matter and still have
/// a tiny p-value.
/// </remarks>
public sealed class ItemCheck
{
    private readonly ImmutableArray<ItemCheckLevel> _levels;

    internal ItemCheck(string name, int answerCount, double gap, double pValue, ImmutableArray<ItemCheckLevel> levels)
    {
        Name = name;
        AnswerCount = answerCount;
        Gap = gap;
        PValue = pValue;
        _levels = levels;
    }

    /// <summary>Gets the name of the item.</summary>
    public string Name { get; }

    /// <summary>Gets the number of people who answered the item.</summary>
    public int AnswerCount { get; }

    /// <summary>Gets the typical distance between the share of people who said yes and the share that the model expects.</summary>
    /// <remarks>
    /// <para>
    /// It is the root mean square of that distance over the abilities of the people who answered. A value of 0.05 means that the
    /// two shares typically differ by 5 percentage points. Other programs call it the root mean square deviation, or RMSD.
    /// </para>
    /// <para>
    /// It is above 0 even if the model is right, because the people are a sample. It is also a little too small if the item is
    /// wrong, because the model helps to say what ability each person has. The fewer items there are, the more this matters.
    /// </para>
    /// </remarks>
    public double Gap { get; }

    /// <summary>
    /// Gets how often chance alone would give a result at least this far from the curve if the model were right. It is NaN if
    /// the answers cannot tell.
    /// </summary>
    public double PValue { get; }

    /// <summary>Gets the people in five ranges of ability, from the lowest to the highest.</summary>
    public IReadOnlyList<ItemCheckLevel> Levels => _levels;

    /// <summary>Writes the name, the gap and the p-value in the invariant culture.</summary>
    public override string ToString() => string.Create(CultureInfo.InvariantCulture,
        $"{Name}: a gap of {Gap:F3}, with a p-value of {PValue:G2}");
}
