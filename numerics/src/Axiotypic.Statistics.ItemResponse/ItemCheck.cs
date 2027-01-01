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

    /// <summary>
    /// Gets the typical distance between the curve of the model and the curve that describes the answers to this item best. It is
    /// NaN if the answers cannot tell.
    /// </summary>
    /// <remarks>
    /// <para>
    /// It is the root mean square of that distance over the abilities of the people who answered. A value of 0.05 means that the
    /// chance of a yes typically differs by 5 percentage points. The log odds of the better curve also depend on the square of
    /// ability, so it can level off or turn back. The other items stay as they are.
    /// </para>
    /// <para>
    /// It is above 0 even if the model is right, because the people are a sample. The fewer people and items there are, the
    /// larger it is by chance.
    /// </para>
    /// <para>
    /// With few people or items, a curve can fit better and better as it gets steeper, without an end. Then no curve is the best
    /// one, and this is NaN. The item can still have a p-value.
    /// </para>
    /// </remarks>
    public double Gap { get; }

    /// <summary>
    /// Gets how often chance alone would give a result at least this far from the curve if the model were right. It is NaN if
    /// the answers cannot tell.
    /// </summary>
    public double PValue { get; }

    /// <summary>
    /// Gets the people in five ranges of ability, from the lowest to the highest. Their numbers are NaN if <see cref="Gap"/> is.
    /// </summary>
    public IReadOnlyList<ItemCheckLevel> Levels => _levels;

    /// <summary>Writes the name, the gap and the p-value in the invariant culture.</summary>
    public override string ToString() => string.Create(CultureInfo.InvariantCulture,
        $"{Name}: a gap of {Gap:F3}, with a p-value of {PValue:G2}");
}
