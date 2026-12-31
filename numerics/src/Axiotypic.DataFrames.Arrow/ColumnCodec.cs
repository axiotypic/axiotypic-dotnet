// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using Apache.Arrow;
using Apache.Arrow.Types;
using Axiotypic.DataFrames.Serialization;

namespace Axiotypic.DataFrames.Arrow;

internal abstract class ColumnCodec(SeriesDataType type, ArrowTypeId id)
{
    internal SeriesDataType Type { get; } = type;
    internal ArrowTypeId Id { get; } = id;
    internal abstract IArrowArray Write(ReadOnlySeries series, Dictionary<string, string> metadata);
    internal abstract ReadOnlySeries Read(Field field, IReadOnlyList<RecordBatch> batches, int column, int length);
}

internal sealed class ColumnCodec<T, TValue>(
    ArrowTypeId id,
    Func<IArrowArray, int, TValue> read,
    Func<IEnumerable<TValue>, ValueWriter<TValue>> createWriter,
    Func<TValue, T> wrap,
    Func<T, TValue> unwrap,
    T missing) : ColumnCodec(Series.GetDataType<T>(), id)
    where T : IEquatable<T>
    where TValue : IEquatable<TValue>
{
    internal override IArrowArray Write(ReadOnlySeries series, Dictionary<string, string> metadata)
    {
        var source = (ReadOnlySeries<T>)series;
        var categories = source.Categories;
        if (FrameSeries<T>.Membership(categories.Comparers).Equality != EqualityComparer<T>.Default)
        {
            throw new InvalidDataException("Arrow cannot preserve custom category comparisons.");
        }

        if (source.HasValueLabels)
        {
            metadata.Add(ArrowFrame.LabelsKey, JsonSerializer.Serialize(source.ValueLabels,
                DataFrameJsonSerializationContext.Default.ReadOnlyValueLabelCollection));
        }

        if (!source.IsCategorical && !categories.IsOrdered)
        {
            return WriteValues(source);
        }

        var positions = FrameKeys.Positions(categories.Comparers);
        var levels = categories.ToArray();
        foreach (var category in levels)
        {
            if (CategorySet.IsMissing(category))
            {
                throw new InvalidDataException("A dictionary level cannot be missing.");
            }

            positions.Add(category, positions.Count);
        }

        var indices = new Int32Array.Builder();
        foreach (var value in source.AsReadOnlySpan())
        {
            if (CategorySet.IsMissing(value))
            {
                indices.AppendNull();
            }
            else
            {
                int position = positions[value];
                // Equality alone can merge two offsets for an instant or the two signs of zero.
                if (!SameRepresentation(unwrap(value), unwrap(levels[position])))
                {
                    throw new InvalidDataException("A value differs from its dictionary level.");
                }

                indices.Append(position);
            }
        }

        var dictionary = WriteValues(levels);
        var type = new DictionaryType(Int32Type.Default, dictionary.Data.DataType, categories.IsOrdered);
        return new DictionaryArray(type, indices.Build(), dictionary);
    }

    private static bool SameRepresentation(TValue value, TValue level) => value switch
    {
        DateTimeOffset instant => instant.EqualsExact((DateTimeOffset)(object)level),
        DateTime time => time.Kind == ((DateTime)(object)level).Kind,
        double number => double.IsNegative(number) == double.IsNegative((double)(object)level),
        float number => float.IsNegative(number) == float.IsNegative((float)(object)level),
        Half number => Half.IsNegative(number) == Half.IsNegative((Half)(object)level),
        _ => true,
    };

    private IArrowArray WriteValues(IEnumerable<T> source)
    {
        var writer = createWriter(source.Where(value => !CategorySet.IsMissing(value)).Select(unwrap));
        foreach (var value in source)
        {
            if (CategorySet.IsMissing(value))
            {
                writer.AppendNull();
            }
            else
            {
                writer.Append(unwrap(value));
            }
        }

        return writer.Build();
    }

    internal override ReadOnlySeries Read(Field field, IReadOnlyList<RecordBatch> batches, int column, int length)
    {
        string? name = field.Name;
        if (field.Metadata?.TryGetValue(ArrowFrame.UnnamedKey, out var marker) == true)
        {
            if (marker != "true" || !string.IsNullOrEmpty(name))
            {
                throw new InvalidDataException("axiotypic.unnamed requires the value 'true' and an empty field name.");
            }

            name = null;
        }

        ReadOnlyValueLabelCollection<T>? labels = null;
        if (field.Metadata?.GetValueOrDefault(ArrowFrame.LabelsKey) is { } json)
        {
            labels = JsonSerializer.Deserialize(json, DataFrameJsonSerializationContext.Default.ReadOnlyValueLabelCollection)
                as ReadOnlyValueLabelCollection<T> ?? throw new InvalidDataException("The label type differs from the field type.");
        }

        var values = new T[length];
        T[]? levels = null;
        ArrayData? dictionary = null;
        int start = 0;
        foreach (var batch in batches)
        {
            var array = batch.Column(column);
            if (array is DictionaryArray encoded)
            {
                if (dictionary != encoded.Dictionary.Data)
                {
                    var current = ReadLevels(encoded.Dictionary);
                    if (levels is not null && !current.AsSpan().SequenceEqual(levels))
                    {
                        throw new InvalidDataException("The dictionary changed between batches.");
                    }

                    levels = current;
                    dictionary = encoded.Dictionary.Data;
                }

                array = encoded.Indices;
            }

            for (int i = 0; i < array.Length; i++)
            {
                if (array.IsNull(i))
                {
                    // A plain string can hold null, but a dictionary of strings cannot list it as a level.
                    if (!field.IsNullable || !CategorySet.IsMissing(missing) || (levels is not null && missing is null))
                    {
                        throw new InvalidDataException("The field type cannot store nulls.");
                    }

                    values[start + i] = missing;
                }
                else
                {
                    values[start + i] = levels is null ? ReadPresent(array, i) : levels[Index(array, i)];
                }
            }

            start += array.Length;
        }

        ReadOnlyCategorySet<T>? categories = null;
        if (field.DataType is DictionaryType type)
        {
            // Use the same collision-resistant lookup as the frame JSON reader for external keys.
            var set = new CategorySet<T>(levels?.Length ?? 0, type.Ordered);
            foreach (var level in levels ?? [])
            {
                if (!set.Add(level))
                {
                    throw new InvalidDataException("Duplicate dictionary levels.");
                }
            }

            categories = set.AsReadOnly();
        }

        // Every present dictionary value came from the checked levels. There is no need to look up each one again.
        return new ReadOnlySeries<T>(values, name, categories, labels, skipCategoryValidation: true);
    }

    private T ReadPresent(IArrowArray array, int index)
    {
        var value = read(array, index);
        if (CategorySet.IsMissing(value))
        {
            throw new InvalidDataException("A present NaN would become a missing value.");
        }

        return wrap(value);
    }

    private T[] ReadLevels(IArrowArray array)
    {
        if (array.Length > ArrowFrame.MaxLevels)
        {
            throw new InvalidDataException("Too many dictionary levels.");
        }

        ArrowFrame.CheckBuffers(array);
        var levels = new T[array.Length];
        for (int i = 0; i < levels.Length; i++)
        {
            if (array.IsNull(i))
            {
                throw new InvalidDataException("A dictionary level cannot be null.");
            }

            levels[i] = ReadPresent(array, i);
        }

        return levels;
    }

    private static int Index(IArrowArray array, int i) => array switch
    {
        Int8Array a => a.Values[i],
        UInt8Array a => a.Values[i],
        Int16Array a => a.Values[i],
        UInt16Array a => a.Values[i],
        Int32Array a => a.Values[i],
        UInt32Array a => checked((int)a.Values[i]),
        Int64Array a => checked((int)a.Values[i]),
        UInt64Array a => checked((int)a.Values[i]),
        _ => throw new InvalidDataException("Dictionary indices must be integers."),
    };
}
