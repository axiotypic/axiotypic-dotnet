// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Outcomes;

/// <summary>Opts a partial C# union into generation of its common outcome view.</summary>
public interface IOutcomeUnion
{
    /// <summary>Gets the selected case.</summary>
    /// <exception cref="InvalidOperationException">The union is empty, as a <see langword="default"/> one is.</exception>
    Outcome AsOutcome { get; }
}
