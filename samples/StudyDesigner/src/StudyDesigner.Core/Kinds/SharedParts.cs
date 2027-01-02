// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;

namespace StudyDesigner.Core.Kinds;

/// <summary>
/// The latest version of each part that several kinds of study use. A person who changes the kind finds these inputs as they left
/// them. The type of a part is its name, so a new part needs no change here.
/// </summary>
public sealed class SharedParts
{
    private readonly ImmutableDictionary<Type, object> _parts;

    private SharedParts(ImmutableDictionary<Type, object> parts) => _parts = parts;

    /// <summary>No parts.</summary>
    public static SharedParts Empty { get; } = new(ImmutableDictionary<Type, object>.Empty);

    /// <summary>Adds a part, or replaces the one of the same type.</summary>
    /// <typeparam name="T">The type of the part.</typeparam>
    /// <param name="part">The part.</param>
    public SharedParts With<T>(T part)
        where T : notnull => new(_parts.SetItem(typeof(T), part));

    /// <summary>Gets a part.</summary>
    /// <typeparam name="T">The type of the part.</typeparam>
    /// <param name="fallback">The result if there is no part of this type.</param>
    public T Get<T>(T fallback)
        where T : notnull => _parts.TryGetValue(typeof(T), out var part) ? (T)part : fallback;
}
