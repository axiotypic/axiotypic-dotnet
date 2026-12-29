// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.DataFrames;

/// <summary>A named calculation that returns one value per observed group.</summary>
public sealed class GroupSummary
{
    internal GroupSummary(string name, Func<FrameGroups, string, ReadOnlySeries> evaluate) =>
        (Name, Evaluate) = (name, evaluate);

    /// <summary>Gets the output column name.</summary>
    public string Name { get; }

    internal Func<FrameGroups, string, ReadOnlySeries> Evaluate { get; }

    /// <summary>Gives this calculation a different output name.</summary>
    public GroupSummary As(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        return new(name, Evaluate);
    }
}
