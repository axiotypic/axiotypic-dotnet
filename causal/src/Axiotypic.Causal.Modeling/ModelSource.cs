// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Causal.Modeling;

/// <summary>One source in the fitted schema and its resolution against the graph.</summary>
public sealed class ModelSource
{
    internal ModelSource(string name, SourceRole role, DagVariable? variable, bool mapped, DesignInput? input,
        IReadOnlyList<Term> terms, VaryingBlock? block)
    {
        Name = name;
        Role = role;
        Variable = variable;
        IsExplicit = mapped;
        Input = input;
        Terms = terms;
        Block = block;
    }

    /// <summary>Gets the source name, including any literal punctuation.</summary>
    public string Name { get; }

    /// <summary>Gets the role of the source in the specification.</summary>
    public SourceRole Role { get; }

    /// <summary>Gets the matching variable, or null for an unresolved or ambiguous name.</summary>
    public DagVariable? Variable { get; }

    /// <summary>Gets whether the caller supplied this match in a variable map.</summary>
    public bool IsExplicit { get; }

    /// <summary>Gets the original typed input with its fitted transformation, or null outside a design.</summary>
    public DesignInput? Input { get; }

    /// <summary>Gets the terms using this source in schema order, including interactions.</summary>
    public IReadOnlyList<Term> Terms { get; }

    /// <summary>Gets the block for a group or local predictor, or null for a population source.</summary>
    public VaryingBlock? Block { get; }
}
