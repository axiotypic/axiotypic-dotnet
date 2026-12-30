// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics.CodeAnalysis;

namespace Axiotypic.DataFrames.Import;

// One field of a FrameDataReader. The reader checks the row, and checks for null before it asks for a value.
internal abstract class OutputColumn(string name, bool allowsNull)
{
    // The members of a field's type that DbDataReader.GetFieldType promises to keep in a trimmed program.
    internal const DynamicallyAccessedMemberTypes FieldMembers =
        DynamicallyAccessedMemberTypes.PublicFields | DynamicallyAccessedMemberTypes.PublicProperties;

    internal string Name { get; } = name;

    internal bool AllowsNull { get; } = allowsNull;

    [DynamicallyAccessedMembers(FieldMembers)]
    internal abstract Type FieldType { get; }

    internal abstract bool IsNull(int row);

    internal abstract object GetValue(int row);
}

// Knows the type that it supplies, but not the type that the series holds.
internal abstract class OutputColumn<TValue>(string name, bool allowsNull) : OutputColumn(name, allowsNull)
{
    internal abstract TValue Read(int row);
}

// A column without a test for null never supplies one. The tests take the concrete type, because CategorySet.IsMissing
// boxes each value until the runtime has optimized it.
internal sealed class OutputColumn<T, [DynamicallyAccessedMembers(FieldMembers)] TValue>(
    IReadOnlySeries<T> series, string name, Func<T, bool>? isNull, Func<T, TValue> convert)
    : OutputColumn<TValue>(name, isNull is not null) where T : IEquatable<T> where TValue : notnull
{
    [DynamicallyAccessedMembers(FieldMembers)]
    internal override Type FieldType => typeof(TValue);

    internal override bool IsNull(int row) => isNull is not null && isNull(series[row]);

    internal override object GetValue(int row) => Read(row);

    internal override TValue Read(int row) => convert(series[row]);
}
