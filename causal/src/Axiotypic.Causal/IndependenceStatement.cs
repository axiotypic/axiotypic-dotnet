// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Causal;

/// <summary>Two observed variables that a graph implies are independent, given a smallest set of observed variables.</summary>
/// <remarks>
/// A test that rejects the statement is evidence against the assumptions behind the graph or the test. It is not proof,
/// because a valid test can also reject a true statement by chance. The more statements you test, the more likely it is
/// that this happens at least once. Agreement does not establish the direction of an arrow, because different graphs can
/// imply the same statement.
/// </remarks>
public sealed class IndependenceStatement
{
    internal IndependenceStatement(DagVariable first, DagVariable second, IReadOnlyList<DagVariable> given)
    {
        First = first;
        Second = second;
        Given = given;
    }

    /// <summary>Gets the variable of the pair that was declared first.</summary>
    public DagVariable First { get; }

    /// <summary>Gets the other variable of the pair.</summary>
    public DagVariable Second { get; }

    /// <summary>
    /// Gets the read-only set of variables to hold fixed, in declaration order. It is empty if the pair is independent
    /// without holding any variable fixed. No set with fewer observed variables separates the pair.
    /// </summary>
    public IReadOnlyList<DagVariable> Given { get; }
}
