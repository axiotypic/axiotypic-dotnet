// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Values.Units;

namespace Axiotypic.Measurements;

/// <summary>A validation failure that can be reported without disclosing the submitted value.</summary>
/// <param name="Code">A stable machine-readable identifier.</param>
/// <param name="Path">The field or component that failed validation.</param>
/// <param name="Message">A description of the problem.</param>
/// <param name="DefinitionId">The requested or affected variable, when known.</param>
public sealed record ValidationIssue(string Code, string Path, string Message, DefinitionId? DefinitionId = null)
{
    /// <summary>The precise cause of a failed unit conversion, when applicable.</summary>
    public ConversionError? ConversionError { get; init; }
}
