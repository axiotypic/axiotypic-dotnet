// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Localization.Generators.Resources.Parsing;

/// <summary>
/// Represents a formatting hole in a resource string.
/// </summary>
internal sealed record Hole
{
    /// <summary>
    /// The name of the hole.
    /// </summary>
    public string Name { get; set; } = null!;

    /// <summary>The resource token name before parameter-name normalization.</summary>
    public string? TokenName { get; set; }

    /// <summary>
    /// The type of the hole, if constrained to a type.
    /// </summary>
    public string? Type { get; set; }
}
