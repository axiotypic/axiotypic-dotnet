// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.ObjectModel;

namespace Axiotypic.Localization.Generators.Resources.Parsing;

/// <summary>
/// Represents an item in a resource file.
/// </summary>
internal sealed record ResourceItem
{
    /// <summary>
    /// The key of the resource item.
    /// </summary>
    public string Key { get; set; } = null!;

    /// <summary>
    /// The formatting holes, if any, in the resource item.
    /// </summary>
    public ReadOnlyCollection<Hole> Holes { get; set; } = new([]);

    /// <summary>
    /// Creates a new <see cref="ResourceItem"/>
    /// </summary>
    public static ResourceItem Create(string key, ReadOnlyCollection<Hole> holes)
    {
        return new ResourceItem
        {
            Key = key,
            Holes = holes
        };
    }
}
