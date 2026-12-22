// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Modeling;

/// <summary>Covariance structure among the coefficients within a group.</summary>
public enum Covariance
{
    /// <summary>Allow all pairwise correlations.</summary>
    Unstructured,
    /// <summary>Separate scales with zero correlations.</summary>
    Diagonal,
}

/// <summary>A local design and group membership. Identity is specific to a bound specification.</summary>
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

    internal void Validate(RegressionSpec spec)
    {
        if (Groups.RowCount != spec.Design.RowCount || Design.RowCount != spec.Design.RowCount)
        {
            throw new ArgumentException("Supply one group and local design row per observation.");
        }

        if (Design.Schema.Terms.Any(t => t.Kind is not (TermKind.Intercept or TermKind.Continuous)))
        {
            throw new ArgumentException("Only intercepts and continuous main effects can vary.");
        }

        ValidateNames(spec.Response, spec.Offset);
        Groups.ValidateRows(spec.Design);
        Groups.ValidateRows(Design);
        CheckInputs(spec.Design);
        foreach (var block in spec.Varying)
        {
            Groups.ValidateRows(block.Design);
            block.Groups.ValidateRows(Design);
            CheckInputs(block.Design);
            if (block.Groups.Name == Groups.Name)
            {
                if (!block.Groups.SharesLevels(Groups))
                {
                    throw new ArgumentException($"Reuse the same fitted GroupIndex for all blocks grouped by '{Groups.Name}'.");
                }

                if (!block.Groups.Codes.SequenceEqual(Groups.Codes))
                {
                    throw new ArgumentException($"Conflicting membership for '{Groups.Name}'.");
                }

                if (Design.Schema.Terms.Any(t => block.Design.Schema.Terms.Any(u => u.Kind == t.Kind && u.Name == t.Name)))
                {
                    throw new ArgumentException($"Overlapping varying terms for '{Groups.Name}'.");
                }
            }
        }
    }

    internal void ValidateNames(Response response, Offset? offset)
    {
        foreach (var name in Design.Schema.Inputs.Select(x => x.Name).Append(Groups.Name))
        {
            if (name == response.Name || name == (response as BinomialResponse)?.TrialsName || name == offset?.Name)
            {
                throw new ArgumentException($"Duplicate input '{name}'.");
            }
        }
    }

    private void CheckInputs(DesignMatrix other)
    {
        foreach (var input in Design.Schema.Inputs)
        {
            if (other.Schema.Inputs.FirstOrDefault(x => x.Name == input.Name) is not { } shared)
            {
                continue;
            }

            if (!input.SameTransform(shared))
            {
                throw new ArgumentException($"Conflicting transforms for '{input.Name}'.");
            }

            var local = Design.Schema.Term(input.Name).ColumnIndices[0];
            var column = other.Schema.Term(input.Name).ColumnIndices[0];
            for (var i = 0; i < Design.RowCount; i++)
            {
                if (!Design[i, local].Equals(other[i, column]))
                {
                    throw new ArgumentException($"Conflicting values of '{input.Name}' at row {i}.");
                }
            }
        }
    }
}
