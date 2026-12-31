// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.CommandLine;

/// <summary>One count for a <see cref="ProgressDisplay"/> to show.</summary>
/// <param name="Name">The name of the work, such as a chain or a set of replicates. It is empty in a default step.</param>
/// <param name="Completed">How many have finished.</param>
/// <param name="Total">How many there are, or <see langword="null"/> if that is not known.</param>
public readonly record struct ProgressStep(string Name, long Completed, long? Total = null)
{
    // A default step has null here. An empty name is null too, so that the two are equal and have the same hash code.
    private readonly string? _name = NullIfEmpty(Name);

    /// <summary>The name of the work, such as a chain or a set of replicates. It is empty in a default step.</summary>
    public string Name
    {
        get => _name ?? "";
        init => _name = NullIfEmpty(value);
    }

    // Without these two, ToString would put the name last.
    /// <summary>How many have finished.</summary>
    public long Completed { get; init; } = Completed;

    /// <summary>How many there are, or <see langword="null"/> if that is not known.</summary>
    public long? Total { get; init; } = Total;

    private static string? NullIfEmpty(string? name) => string.IsNullOrEmpty(name) ? null : name;
}
