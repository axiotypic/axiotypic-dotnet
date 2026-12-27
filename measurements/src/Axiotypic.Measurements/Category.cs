// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Measurements;

/// <summary>A stable category key, its stored code and a localized display label.</summary>
public sealed class Category<T> where T : notnull
{
    /// <summary>Creates a category. Supply an immutable code with stable equality and hashing.</summary>
    /// <exception cref="ArgumentNullException">The code is null.</exception>
    /// <exception cref="ArgumentException">The key or label is null or blank.</exception>
    public Category(string key, T code, string label)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        ArgumentNullException.ThrowIfNull(code);
        ArgumentException.ThrowIfNullOrWhiteSpace(label);
        Key = key;
        Code = code;
        Label = label;
    }

    /// <summary>The case-sensitive key identifying the meaning.</summary>
    public string Key { get; }

    /// <summary>The value stored for this category.</summary>
    public T Code { get; }

    /// <summary>A display label. Multiple categories can share a label.</summary>
    public string Label { get; }
}
