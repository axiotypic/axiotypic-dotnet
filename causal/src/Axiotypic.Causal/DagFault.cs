// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Causal;

/// <summary>One reason a graph could not be built.</summary>
public sealed class DagFault
{
    internal DagFault(DagFaultCode code, IReadOnlyList<DagVariable> variables)
    {
        Code = code;
        Variables = variables;
    }

    /// <summary>Gets the kind of fault.</summary>
    public DagFaultCode Code { get; }

    /// <summary>
    /// Gets the offending declaration as a read-only list. It holds the declared variable for an ID fault, the source
    /// and target for an arrow fault, or the variables of a directed cycle with its start repeated at the end.
    /// </summary>
    public IReadOnlyList<DagVariable> Variables { get; }

    /// <summary>
    /// Returns the code and the variables, such as <c>DuplicateId: a</c>, <c>SelfLoop: a -> a</c> or
    /// <c>Cycle: a -> b -> a</c>.
    /// </summary>
    /// <remarks>
    /// A latent variable says so, and each control character in an ID shows as an escape, as in <see cref="Dag.ToString"/>.
    /// Quotation marks enclose a blank ID.
    /// </remarks>
    public override string ToString() => $"{Code}: {string.Join(" -> ", Variables.Select(GraphText.ShownOrQuoted))}";
}
