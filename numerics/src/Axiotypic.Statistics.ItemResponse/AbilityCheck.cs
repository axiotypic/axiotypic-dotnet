// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Globalization;

namespace Axiotypic.Statistics.ItemResponse;

/// <summary>Whether the abilities of the people follow the normal curve that the fit assumed.</summary>
/// <remarks>
/// Look at the size first, and then at the p-value. With thousands of people a gap can be too small to matter and still have
/// a tiny p-value.
/// </remarks>
public sealed class AbilityCheck
{
    private readonly ImmutableArray<AbilityCheckLevel> _levels;

    internal AbilityCheck(string? group, int personCount, double gap, double pValue, ImmutableArray<AbilityCheckLevel> levels)
    {
        Group = group;
        PersonCount = personCount;
        Gap = gap;
        PValue = pValue;
        _levels = levels;
    }

    /// <summary>Gets the name of the group, or <see langword="null"/> for a fit without groups.</summary>
    public string? Group { get; }

    /// <summary>Gets the number of people.</summary>
    public int PersonCount { get; }

    /// <summary>
    /// Gets the largest distance between the normal curve and the curve that describes the answers best. It is NaN if the
    /// answers cannot tell.
    /// </summary>
    /// <remarks>
    /// <para>
    /// For any ability, compare the share of the people below it under the two curves. This is the largest difference. A value of
    /// 0.08 means that the normal curve puts 8 percentage points too many or too few of the people below some ability.
    /// </para>
    /// <para>
    /// The other curve is the one of a fit to the same answers with <see cref="AbilityShape.Estimated"/>. In a fit with groups,
    /// it comes from the answers of the group alone. If that fit fails, this is NaN. That is common with few people or few
    /// items. There can still be a p-value.
    /// </para>
    /// <para>
    /// It is above 0 even if the normal curve is right, because the people are a sample. The fewer people and items there are,
    /// the larger it is by chance. That curve can bend in only two ways. So if ability is far from normal, this can be too
    /// small.
    /// </para>
    /// </remarks>
    public double Gap { get; }

    /// <summary>
    /// Gets how often chance alone would give answers at least this far from what the normal curve expects if the model were
    /// right. It is NaN if the answers cannot tell.
    /// </summary>
    public double PValue { get; }

    /// <summary>
    /// Gets the shares of the people in five ranges of ability, from the lowest to the highest. The estimated shares are NaN if
    /// <see cref="Gap"/> is.
    /// </summary>
    public IReadOnlyList<AbilityCheckLevel> Levels => _levels;

    /// <summary>Writes the name of any group, the gap and the p-value in the invariant culture.</summary>
    public override string ToString() => string.Create(CultureInfo.InvariantCulture,
        $"{Group ?? "everyone"}: a gap of {Gap:F3}, with a p-value of {PValue:G2}");
}
