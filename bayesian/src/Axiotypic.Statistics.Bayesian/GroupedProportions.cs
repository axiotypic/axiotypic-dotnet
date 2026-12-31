// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>One vector of category proportions per group, in the order of the group keys.</summary>
public sealed class GroupedProportions
{
    internal GroupedProportions(Expr values, GroupIndex groups, Dimension categories) =>
        (Values, Groups, Categories) = (values, groups, categories);

    /// <summary>Gets all the proportions, with the categories of each group together.</summary>
    public Expr Values { get; }

    /// <summary>Gets the fitted grouping. Use its Map method to predict for other rows with known keys.</summary>
    public GroupIndex Groups { get; }

    /// <summary>Gets the order of the categories within each group.</summary>
    public Dimension Categories { get; }

    /// <summary>Gets one category's proportion in each group. Index the result with the grouping for one value per row.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The category is outside the zero-based range.</exception>
    public Expr this[int category]
    {
        get
        {
            ArgumentOutOfRangeException.ThrowIfNegative(category);
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(category, Categories.Length);
            var indices = new int[Groups.Count];
            for (var i = 0; i < indices.Length; i++)
            {
                indices[i] = (i * Categories.Length) + category;
            }

            return new Expr(Operation.Gather, indices.Length, Values, indices: indices, dimension: Dimension.ForGroups(Groups));
        }
    }
}
