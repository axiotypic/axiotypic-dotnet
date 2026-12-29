// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.MachineLearning;

/// <summary>Says which outcomes can exchange places if the hypothesis under test is true.</summary>
/// <remarks>
/// <para>Outcomes can exchange places if every such reordering of them was equally likely. The study design has to justify
/// that. The data cannot. The rules here do not suit a time series, or repeated visits with an outcome of their own.</para>
/// <para>A rule keeps numbers for the groups and blocks, and not their labels.</para>
/// </remarks>
public sealed class OutcomeExchange
{
    private readonly RowLabels? _groups;
    private readonly RowLabels? _blocks;

    private OutcomeExchange(RowLabels? groups, RowLabels? blocks) => (_groups, _blocks) = (groups, blocks);

    /// <summary>Gets the rule that any two rows can exchange outcomes.</summary>
    /// <remarks>Use it only if the rows are independent, such as one row per person. Rows from the same person, place or
    /// stretch of time are usually not.</remarks>
    public static OutcomeExchange BetweenRows { get; } = new(null, null);

    /// <summary>Lets whole groups exchange outcomes. All rows of a group must have the same outcome.</summary>
    /// <remarks>Use it if the groups are independent and each has a single outcome, such as one diagnosis per child that is
    /// repeated on each of the child's visits. If the number of rows of a group can depend on its outcome, use
    /// <see cref="Within{T}"/> to exchange outcomes only between groups of the same size.</remarks>
    /// <param name="groups">The label of the group of each row, such as a child.</param>
    /// <exception cref="ArgumentException">There are no labels, or a label is missing.</exception>
    public static OutcomeExchange BetweenGroups<T>(IReadOnlyList<T> groups) where T : notnull, IEquatable<T> =>
        new(RowLabels.Create(groups, nameof(groups)), null);

    /// <summary>Returns the same rule, but only between rows or groups with the same block label.</summary>
    /// <remarks>Use it if outcomes are comparable only within a block, such as a clinic or an age band.</remarks>
    /// <param name="blocks">The label of the block of each row. All rows of a group must have the same one.</param>
    /// <exception cref="ArgumentException">There are no labels, a label is missing, the number of labels does not suit the
    /// groups, or a group is in two blocks.</exception>
    /// <exception cref="InvalidOperationException">The rule already has blocks.</exception>
    public OutcomeExchange Within<T>(IReadOnlyList<T> blocks) where T : notnull, IEquatable<T>
    {
        if (_blocks is not null)
        {
            throw new InvalidOperationException("The rule already has blocks. Combine both labels into one.");
        }

        var labels = RowLabels.Create(blocks, nameof(blocks));
        if (_groups is not null)
        {
            if (_groups.Codes.Length != labels.Codes.Length)
            {
                throw new ArgumentException($"There are {_groups.Codes.Length} group labels and {labels.Codes.Length} "
                    + "block labels. Supply one of each per row.", nameof(blocks));
            }

            var firstRows = FirstRows(_groups);
            for (var row = 0; row < labels.Codes.Length; row++)
            {
                var first = firstRows[_groups.Codes[row]];
                if (labels.Codes[row] != labels.Codes[first])
                {
                    throw new ArgumentException($"Rows {first} and {row} are in the same group but in different blocks.",
                        nameof(blocks));
                }
            }
        }

        return new OutcomeExchange(_groups, labels);
    }

    /// <summary>Gets whether the rows of a group keep one common outcome.</summary>
    public bool KeepsGroups => _groups is not null;

    /// <summary>Gets whether outcomes stay within blocks.</summary>
    public bool HasBlocks => _blocks is not null;

    /// <summary>Describes the rule in words.</summary>
    public override string ToString() =>
        (KeepsGroups ? "Whole groups exchange outcomes" : "Rows exchange outcomes") + (HasBlocks ? " within blocks" : "");

    // Checks the rule against the outcomes.
    internal ExchangeUnits Resolve(double[] outcomes, string outcomesParameter, string exchangeParameter,
        OutcomeCancellation cancellation)
    {
        cancellation.Check();
        var rows = outcomes.Length;
        if ((_groups ?? _blocks) is { } labels && labels.Codes.Length != rows)
        {
            throw new ArgumentException($"The rule is for {labels.Codes.Length} rows, but there are {rows} outcomes.",
                exchangeParameter);
        }

        var firstRows = _groups is null ? Sequence(rows, cancellation) : FirstRows(_groups, cancellation);
        var unitOfRow = _groups?.Codes ?? firstRows;
        if (_groups is not null)
        {
            for (var row = 0; row < rows; row++)
            {
                cancellation.Visit(OutcomeStep.CheckGroup, row);
                var first = firstRows[unitOfRow[row]];
                if (outcomes[row] != outcomes[first])
                {
                    throw new ArgumentException($"Rows {first} and {row} are in the same group but have different outcomes. "
                        + "Only groups with a single outcome can exchange outcomes.", outcomesParameter);
                }
            }
        }

        cancellation.Check();
        if (firstRows.Length <= (_blocks?.Sizes.Length ?? 1))
        {
            throw new ArgumentException("No outcome can exchange places with another one. Supply two or more "
                + (KeepsGroups ? "groups" : "rows") + (HasBlocks ? " in at least one block." : "."), exchangeParameter);
        }

        if (_blocks is null)
        {
            var order = _groups is null ? firstRows : Sequence(firstRows.Length, cancellation);
            return new ExchangeUnits(unitOfRow, firstRows, order, [order.Length]);
        }

        // Codes follow first appearance. Count units rather than rows, since a group can span several rows.
        var offsets = new int[_blocks.Sizes.Length];
        for (var unit = 0; unit < firstRows.Length; unit++)
        {
            cancellation.Visit(OutcomeStep.CountUnits, unit);
            offsets[_blocks.Codes[firstRows[unit]]]++;
        }

        // Start each block at its offset. Filling in unit order preserves the order within each block and
        // advances each offset to the end of that block.
        var start = 0;
        for (var block = 0; block < offsets.Length; block++)
        {
            cancellation.Visit(OutcomeStep.StartBlock, block);
            var size = offsets[block];
            offsets[block] = start;
            start += size;
        }

        cancellation.Check();
        var units = new int[firstRows.Length];
        for (var unit = 0; unit < units.Length; unit++)
        {
            cancellation.Visit(OutcomeStep.PlaceUnit, unit);
            var block = _blocks.Codes[firstRows[unit]];
            units[offsets[block]++] = unit;
        }

        return new ExchangeUnits(unitOfRow, firstRows, units, offsets);
    }

    private static int[] Sequence(int length, OutcomeCancellation cancellation)
    {
        var units = new int[length];
        for (var i = 0; i < units.Length; i++)
        {
            cancellation.Visit(OutcomeStep.PlaceUnit, i);
            units[i] = i;
        }

        return units;
    }

    private static int[] FirstRows(RowLabels labels, OutcomeCancellation cancellation = default)
    {
        var first = new int[labels.Sizes.Length];
        for (var row = labels.Codes.Length - 1; row >= 0; row--)
        {
            cancellation.Visit(OutcomeStep.FindFirstRow, labels.Codes.Length - 1 - row);
            first[labels.Codes[row]] = row;
        }

        return first;
    }
}
