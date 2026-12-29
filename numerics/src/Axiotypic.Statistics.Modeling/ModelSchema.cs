// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Modeling;

/// <summary>Everything that a model keeps about its columns: the population design, the groups and the varying blocks.</summary>
/// <remarks>This is what a file holds. It has no training rows, so each group index has no observations.</remarks>
internal sealed class ModelSchema
{
    /// <summary>Holds a population design, groups, or both.</summary>
    public ModelSchema(DesignSchema? population, IReadOnlyList<GroupIndex>? groups = null,
        IReadOnlyList<VaryingSchema>? varying = null)
    {
        Population = population;
        Groups = [.. (groups ?? []).Select(group => group.WithoutRows())];
        var positions = new Dictionary<string, GroupIndex>(StringComparer.Ordinal);
        foreach (var group in Groups)
        {
            if (!positions.TryAdd(group.Name, group))
            {
                throw new ArgumentException("Give each group its own name.", nameof(groups));
            }
        }

        // Every block of one group gets the same object, as the blocks of a specification share one lookup. Look up the
        // name of each group once, because it can be long and many blocks can use it.
        var found = new Dictionary<GroupIndex, GroupIndex>();
        Varying = [.. (varying ?? []).Select(block => block with { Groups = Find(block.Groups) })];

        GroupIndex Find(GroupIndex group)
        {
            if (!found.TryGetValue(group, out var listed))
            {
                listed = positions.TryGetValue(group.Name, out var named) && named.SharesLevels(group)
                    ? named
                    : throw new ArgumentException("List the groups of every varying block.", nameof(varying));
                found.Add(group, listed);
            }

            return listed;
        }
    }

    /// <summary>Gets the population design, or null for a model that uses groups alone.</summary>
    public DesignSchema? Population { get; }

    /// <summary>Gets the groups. Use <c>Map</c> to look up the keys of new rows.</summary>
    public IReadOnlyList<GroupIndex> Groups { get; }

    /// <summary>Gets the varying blocks in order.</summary>
    public IReadOnlyList<VaryingSchema> Varying { get; }

    /// <summary>Takes the schemas and groups of a specification, without its rows.</summary>
    public static ModelSchema From(RegressionSpec spec) => new(
        spec.Design.Schema,
        [.. spec.Varying.Select(block => block.Groups).DistinctBy(group => group.Name)],
        [.. spec.Varying.Select(block => new VaryingSchema(block.Groups, block.Design.Schema, block.Covariance))]);
}

/// <summary>A varying block without its rows. Blocks can share a design with each other or with the population.</summary>
internal sealed record VaryingSchema(GroupIndex Groups, DesignSchema Design, Covariance Covariance);
