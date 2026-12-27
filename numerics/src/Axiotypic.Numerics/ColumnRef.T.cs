// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics;

/// <summary>Identifies a column by its name and exact element type. Holds no series or values.</summary>
public sealed class ColumnRef<T> : ColumnRef where T : IEquatable<T>
{
    internal ColumnRef(string name) : base(name, typeof(T))
    {
    }

    internal override bool Accepts(IReadOnlySeries series) => series is IReadOnlySeries<T>;
}
