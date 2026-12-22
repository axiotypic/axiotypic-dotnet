// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Measurements;

/// <summary>A category for untyped catalogue inspection.</summary>
public sealed record CategoryDescription(string Key, object Code, string Label);

/// <summary>A read-only description of a variable's domain for catalogue browsers.</summary>
public sealed class DomainDescription
{
    internal DomainDescription(DomainKind kind, object? minimum = null, object? maximum = null,
        IReadOnlyList<CategoryDescription>? categories = null)
    {
        Kind = kind;
        Minimum = minimum;
        Maximum = maximum;
        Categories = categories ?? Array.Empty<CategoryDescription>();
    }

    /// <summary>The type of domain being described.</summary>
    public DomainKind Kind { get; }

    /// <summary>The inclusive lower bound for a numeric domain.</summary>
    public object? Minimum { get; }

    /// <summary>The inclusive upper bound for a numeric domain.</summary>
    public object? Maximum { get; }

    /// <summary>Categories in declaration order. The scale determines whether this is rank order.</summary>
    public IReadOnlyList<CategoryDescription> Categories { get; }
}
