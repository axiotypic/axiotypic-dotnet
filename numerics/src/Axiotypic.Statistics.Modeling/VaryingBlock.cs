// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.Statistics.Modeling;

/// <summary>Design columns whose coefficients vary by group, together with the group for each observation.</summary>
/// <remarks>
/// Each population design column has one coefficient shared by all observations. A varying block adds
/// a group-specific deviation for each of its columns. For a random intercept the local design
/// has one column of ones. The group code selects which deviation to add.
/// </remarks>
public sealed class VaryingBlock
{
    internal VaryingBlock(GroupIndex groups, DesignMatrix design, Covariance covariance)
        => (Groups, Design, Covariance) = (groups, design, covariance);

    /// <summary>Gets the group code of each observation and the fitted group levels.</summary>
    public GroupIndex Groups { get; }
    /// <summary>Gets the local columns in coefficient order.</summary>
    public DesignMatrix Design { get; }
    /// <summary>Gets the requested covariance structure.</summary>
    public Covariance Covariance { get; }

    internal VaryingBlock SelectRows(ReadOnlySpan<int> indices) =>
        new(Groups.SelectRows(indices), Design.SelectRows(indices), Covariance);

    /// <summary>Checks a new block. The parameters have the names that a caller of <c>WithVarying</c> uses.</summary>
    internal static void Validate(RegressionSpec spec, GroupIndex groups, DesignMatrix design)
    {
        if (groups.RowCount != spec.Design.RowCount)
        {
            throw new ArgumentException("Supply one group per observation.", nameof(groups));
        }

        if (design.RowCount != spec.Design.RowCount)
        {
            throw new ArgumentException("Supply one local design row per observation.", nameof(design));
        }

        if (design.Schema.Terms.Any(t => t.Kind is not (TermKind.Intercept or TermKind.Continuous)))
        {
            throw new ArgumentException("Only intercepts and continuous main effects can vary.", nameof(design));
        }

        foreach (var name in (string?[])[spec.Response.Name, (spec.Response as BinomialResponse)?.TrialsName, spec.Offset?.Name])
        {
            if (name == groups.Name)
            {
                throw new ArgumentException($"Duplicate input '{MessageText.Describe(name)}'.", nameof(groups));
            }

            if (design.Schema.Inputs.Any(input => input.Name == name))
            {
                throw new ArgumentException($"Duplicate input '{MessageText.Describe(name)}'.", nameof(design));
            }
        }

        groups.ValidateRows(spec.Design);
        groups.ValidateRows(design);
        CheckInputs(design, spec.Design);
        foreach (var block in spec.Varying)
        {
            groups.ValidateRows(block.Design);
            block.Groups.ValidateRows(design);
            CheckInputs(design, block.Design);
            if (block.Groups.Name == groups.Name)
            {
                if (!block.Groups.SharesLevels(groups))
                {
                    throw new ArgumentException(
                        "Reuse the same fitted GroupIndex for all blocks grouped by " +
                        $"'{MessageText.Describe(groups.Name)}'.",
                        nameof(groups));
                }

                if (!block.Groups.Codes.SequenceEqual(groups.Codes))
                {
                    throw new ArgumentException($"Conflicting membership for '{MessageText.Describe(groups.Name)}'.",
                        nameof(groups));
                }

                if (design.Schema.Terms.Any(t => block.Design.Schema.Terms.Any(u => u.Kind == t.Kind && u.Name == t.Name)))
                {
                    throw new ArgumentException($"Overlapping varying terms for '{MessageText.Describe(groups.Name)}'.",
                        nameof(design));
                }
            }
        }
    }

    /// <summary>Whether the block reads an input or a group of this name.</summary>
    internal bool Uses(string name) => name == Groups.Name || Design.Schema.Inputs.Any(input => input.Name == name);

    private static void CheckInputs(DesignMatrix design, DesignMatrix other)
    {
        foreach (var input in design.Schema.Inputs)
        {
            if (other.Schema.Inputs.FirstOrDefault(x => x.Name == input.Name) is not { } shared)
            {
                continue;
            }

            if (!input.SameTransform(shared))
            {
                throw new ArgumentException($"Conflicting transforms for '{MessageText.Describe(input.Name)}'.",
                    nameof(design));
            }

            var local = design.Schema.Term(input.Name).ColumnIndices[0];
            var column = other.Schema.Term(input.Name).ColumnIndices[0];
            for (var i = 0; i < design.RowCount; i++)
            {
                if (!design[i, local].Equals(other[i, column]))
                {
                    throw new ArgumentException(
                        $"Conflicting values of '{MessageText.Describe(input.Name)}' at row {i}.", nameof(design));
                }
            }
        }
    }
}
