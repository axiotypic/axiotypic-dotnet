// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Apache.Arrow;
using Apache.Arrow.Types;

namespace Axiotypic.DataFrames.Arrow;

// Arrow builders take different input types. Keep their conversion to an array independent
// of the two series representations (plain values and values with an NA marker).
internal sealed class ValueWriter<T>(Action<T> append, Action appendNull, Func<IArrowArray> build)
{
    internal void Append(T value) => append(value);
    internal void AppendNull() => appendNull();
    internal IArrowArray Build() => build();
}

internal static class ValueWriter
{
    internal static ValueWriter<T> Primitive<T, TArray, TBuilder>(IArrowArrayBuilder<T, TArray, TBuilder> builder)
        where TArray : IArrowArray
        where TBuilder : IArrowArrayBuilder<TArray> =>
        new(value => builder.Append(value), () => builder.AppendNull(), () => builder.Build(null));

    internal static ValueWriter<T> Text<T>(Func<T, string> convert)
    {
        var builder = new StringArray.Builder();
        return new(value => builder.Append(convert(value), ArrowFrame.Utf8), () => builder.AppendNull(), () => builder.Build());
    }

    // Write the exact integer representation. Converting through DateTimeOffset or decimal
    // in a library builder can round a negative timestamp or overflow a scaled coefficient.
    internal static ValueWriter<T> Fixed<T, TStorage>(IArrowType type, Func<T, TStorage> convert)
        where TStorage : unmanaged
    {
        var values = new ArrowBuffer.Builder<TStorage>();
        var valid = new ArrowBuffer.BitmapBuilder();
        return new(value =>
        {
            values.Append(convert(value));
            valid.Append(true);
        }, () =>
        {
            values.Append(default(TStorage));
            valid.Append(false);
        }, () => ArrowArrayFactory.BuildArray(new ArrayData(type, values.Length, valid.UnsetBitCount, 0,
            [valid.UnsetBitCount == 0 ? ArrowBuffer.Empty : valid.Build(), values.Build()], null)));
    }
}
