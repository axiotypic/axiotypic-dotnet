// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Modeling;

namespace Axiotypic.Causal.Modeling;

/// <summary>One use of a source name. Each interaction contributes both inputs, even if their labels contain punctuation.</summary>
public sealed class ModelSource
{
    internal ModelSource(string name, SourceRole role, Variable? variable, Term? term, DesignInput? input, VaryingBlock? block)
    {
        Name = name;
        Role = role;
        Variable = variable;
        Term = term;
        Input = input;
        Block = block;
    }

    /// <summary>Gets the original source name.</summary>
    public string Name { get; }

    /// <summary>Gets how the specification uses the source.</summary>
    public SourceRole Role { get; }

    /// <summary>Gets the matched variable, or null for an unresolved name.</summary>
    public Variable? Variable { get; }

    /// <summary>Gets the population or local term, if any.</summary>
    public Term? Term { get; }

    /// <summary>Gets the original input, including its element type and fitted encoding, for a term.</summary>
    public DesignInput? Input { get; }

    /// <summary>Gets the varying block for a group or local term, otherwise null.</summary>
    public VaryingBlock? Block { get; }
}
