// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;

namespace Axiotypic.Statistics.ItemResponse;

/// <summary>Whether the answers to two items are more alike than the model expects.</summary>
/// <remarks>
/// Look at the size first, and then at the p-value. With thousands of people a correlation can be too small to matter and still
/// have a tiny p-value.
/// </remarks>
public sealed class ItemPairCheck
{
    internal ItemPairCheck(string first, string second, int personCount, double extraCorrelation, double pValue)
    {
        First = first;
        Second = second;
        PersonCount = personCount;
        ExtraCorrelation = extraCorrelation;
        PValue = pValue;
    }

    /// <summary>Gets the name of the item that comes first in <see cref="ItemFit.Items"/>.</summary>
    public string First { get; }

    /// <summary>Gets the name of the other item.</summary>
    public string Second { get; }

    /// <summary>Gets the number of people who answered both items.</summary>
    public int PersonCount { get; }

    /// <summary>
    /// Gets the correlation between the two answers among people of equal ability, which the model says is 0. It is NaN if the
    /// answers cannot tell.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A positive value means that two equally able people who differ on one item tend to differ on the other in the same way. If
    /// the answer to one of two similar items repeats the other for three people in ten, it is about 0.3. A negative value means
    /// that a yes to one item goes with a no to the other.
    /// </para>
    /// <para>
    /// It is seldom exactly 0 even if the model is right, because the people are a sample.
    /// </para>
    /// <para>
    /// The curves of two items that are alike get too steep in a two-parameter fit, and that hides some of the likeness. If the
    /// values of the two items take up more than a quarter of the evidence, the check finds the curves and the likeness that
    /// describe the answers best together. The values of the other items stay as they are. If those take up more than 15% of the
    /// evidence, this value would be too small, so it is NaN. That is common with fewer than about seven items. The pair can still
    /// have a p-value.
    /// </para>
    /// </remarks>
    public double ExtraCorrelation { get; }

    /// <summary>
    /// Gets how often chance alone would give answers at least this much more or less alike if the model were right. It is NaN if
    /// the answers cannot tell.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Two items have four combinations of answers. The value is NaN if the model expects fewer than two people with one of them,
    /// or if everyone who answered both items gave the same answer to one of them. It is also NaN if people gave more than 64
    /// answers that together say little about their ability.
    /// </para>
    /// <para>
    /// The value is less exact if the answers to some items decided which other items a person got.
    /// </para>
    /// </remarks>
    public double PValue { get; }

    /// <summary>Writes the names, the correlation and the p-value in the invariant culture.</summary>
    public override string ToString() => string.Create(CultureInfo.InvariantCulture,
        $"{First} and {Second}: an extra correlation of {ExtraCorrelation:F2}, with a p-value of {PValue:G2}");
}
