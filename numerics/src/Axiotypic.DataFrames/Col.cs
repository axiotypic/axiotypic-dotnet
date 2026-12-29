// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.DataFrames;

/// <summary>Makes typed column references for use with any frame.</summary>
public static class Col
{
    /// <summary>Requires one column with this name and element type. Names are compared ordinally without trimming.</summary>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is null.</exception>
    /// <exception cref="ArgumentException">The name is blank or a series cannot hold <typeparamref name="T"/>.</exception>
    public static ColumnRef<T> Named<T>(string name) where T : IEquatable<T>
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        Series.ThrowIfNotSupported<T>();
        return new(name);
    }
}
