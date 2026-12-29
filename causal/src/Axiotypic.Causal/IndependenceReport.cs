// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Content;

namespace Axiotypic.Causal;

/// <summary>A bounded list of the independencies between observed variables that a graph implies.</summary>
public sealed class IndependenceReport : IContentSource
{
    internal IndependenceReport(IReadOnlyList<IndependenceStatement> statements, bool isComplete)
    {
        Statements = statements;
        IsComplete = isComplete;
    }

    /// <summary>Gets the read-only list of statements, at most one for each pair, in declaration order of the pairs.</summary>
    public IReadOnlyList<IndependenceStatement> Statements { get; }

    /// <summary>
    /// Gets whether the list has every pair of observed variables that some set of observed variables separates. If this is
    /// false, the graph implies at least one more statement.
    /// </summary>
    public bool IsComplete { get; }

    /// <summary>Counts the pairs, then lists each one with the variables to hold fixed.</summary>
    /// <remarks>
    /// If there are more statements than <see cref="ContentOptions.MaxRows"/>, it lists the first ones and gives the number of
    /// the others. An incomplete list says so, whatever the number of rows.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> is null.</exception>
    public RichContent ToContent(ContentOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        return GraphText.Describe(this, options);
    }

    /// <summary>Writes the count and the first 20 statements as plain text, with the invariant culture.</summary>
    public override string ToString() => TextContentWriter.Render(this);
}
