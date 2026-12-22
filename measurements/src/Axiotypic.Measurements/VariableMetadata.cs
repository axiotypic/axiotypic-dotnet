// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Measurements;

/// <summary>Optional meaning and presentation information for a variable.</summary>
/// <param name="PropertyKey">The property being investigated.</param>
/// <param name="PopulationKey">The population to which the definition applies.</param>
/// <param name="Label">A display label that can be translated.</param>
/// <param name="Description">A description for readers of the catalogue.</param>
public sealed record VariableMetadata(
    string? PropertyKey = null, string? PopulationKey = null, string? Label = null, string? Description = null);
