// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.CompilerServices;
using Axiotypic.DataFrames;
using Axiotypic.Numerics;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.MachineLearning.Modeling;

/// <summary>Builds mixed rows in the original types. The fitted schema owns all encoding decisions.</summary>
internal sealed class FormulaRows
{
    private readonly DesignSchema _schema;
    private readonly Column[] _columns;
    private readonly Dictionary<string, int> _positions;

    internal FormulaRows(DesignSchema schema, IReadOnlyDataFrame reference, IReadOnlyDataFrame rows, CancellationToken token)
    {
        _schema = schema;
        _positions = Enumerable.Range(0, schema.Inputs.Count).ToDictionary(i => schema.Inputs[i].Name, StringComparer.Ordinal);
        var (background, referenceCount) = ReadInputs(reference, _positions, nameof(reference), token);
        var (queries, queryCount) = ReadInputs(rows, _positions, nameof(rows), token);
        ReferenceCount = referenceCount;
        QueryCount = queryCount;
        _columns = new Column[schema.Inputs.Count];
        for (var i = 0; i < _columns.Length; i++)
        {
            _columns[i] = BindColumn(schema.Inputs[i], background[i], queries[i]);
            BytesPerRow += _columns[i].Size;
        }
    }

    internal int ReferenceCount { get; }
    internal int QueryCount { get; }
    internal int BytesPerRow { get; }

    internal DesignMatrix Transform(int query, int mask, int first, int length)
    {
        if (_columns.Length == 0)
        {
            return _schema.Transform(length);
        }

        var columns = new ReadOnlySeries[_columns.Length];
        for (var i = 0; i < columns.Length; i++)
        {
            columns[i] = _columns[i].Mix(query, (mask & (1 << i)) != 0, first, length);
        }

        var design = _schema.Transform(ReadOnlyDataFrame.Create(columns));
        if (design.Missing.Count != 0)
        {
            var missing = design.Missing[0];
            var fromQuery = (mask & (1 << _positions[missing.Input])) != 0;
            var row = fromQuery ? query : first + missing.Row;
            var parameter = fromQuery ? "rows" : "reference";
            throw new ArgumentException($"Missing '{missing.Input}' at row {row}.", parameter);
        }

        return design;
    }

    // With p > 0 inputs, each of the 2^p − 2 partial subsets uses every reference row.
    // The full subset needs just the query. A shared base saves all but one pass over the
    // empty subset. With no inputs the empty and full subsets are the same.
    internal Int128 Evaluations(bool sharedBase) => _columns.Length == 0 ? QueryCount :
        QueryCount + (Int128)ReferenceCount * ((long)QueryCount * ((1 << _columns.Length) - 2) + (sharedBase ? 1 : QueryCount));

    // Keep only the schema's inputs. A frame can have many unrelated columns, even for an intercept alone.
    private static (IReadOnlySeries?[] Inputs, int Rows) ReadInputs(IReadOnlyDataFrame frame,
        Dictionary<string, int> positions, string parameter, CancellationToken token)
    {
        var count = FrameColumnIndex.GetColumnCount(frame, parameter);
        var inputs = new IReadOnlySeries?[positions.Count];
        int? length = null;
        for (var i = 0; i < count; i++)
        {
            token.ThrowIfCancellationRequested();
            var column = FrameColumnIndex.Read(frame, i, ref length, parameter);
            if (column.Name is { } name && positions.TryGetValue(name, out var position))
            {
                if (inputs[position] is not null)
                {
                    throw FrameExtensions.Ambiguous(name, parameter);
                }

                inputs[position] = column;
            }
        }

        return length is > 0 ? (inputs, length.Value) : throw new ArgumentException("Supply a nonempty data frame.", parameter);
    }

    // Dispatch once per input. Keeping the original types preserves distinct keys such as adjacent large integers.
    private static Column BindColumn(DesignInput input, IReadOnlySeries? reference, IReadOnlySeries? rows)
    {
        Column Bind<T>() where T : IEquatable<T>
        {
            IReadOnlySeries<T> Require(IReadOnlySeries? column, string parameter)
            {
                if (column is null)
                {
                    throw FrameExtensions.Missing(input.Name, parameter);
                }

                return column.ItemType == typeof(T) && column is IReadOnlySeries<T> typed ? typed :
                    throw new ArgumentException($"Input '{input.Name}' requires {typeof(T).Name} values.", parameter);
            }

            return new TypedColumn<T>(input.Name, Require(reference, nameof(reference)), Require(rows, nameof(rows)));
        }

        return Series.GetDataType(input.ItemType) switch
        {
            SeriesDataType.Float64 => Bind<double>(),
            SeriesDataType.Float32 => Bind<float>(),
            SeriesDataType.Float16 => Bind<Half>(),
            SeriesDataType.Int64 => Bind<long>(),
            SeriesDataType.UInt64 => Bind<ulong>(),
            SeriesDataType.Int32 => Bind<int>(),
            SeriesDataType.UInt32 => Bind<uint>(),
            SeriesDataType.Int16 => Bind<short>(),
            SeriesDataType.UInt16 => Bind<ushort>(),
            SeriesDataType.Int8 => Bind<sbyte>(),
            SeriesDataType.UInt8 => Bind<byte>(),
            SeriesDataType.DateTime64 => Bind<DateTime64>(),
            SeriesDataType.DateTime => Bind<DateTime>(),
            SeriesDataType.DateTimeOffset => Bind<DateTimeOffset>(),
            SeriesDataType.Bool => Bind<bool>(),
            SeriesDataType.Char => Bind<char>(),
            SeriesDataType.String => Bind<string>(),
            SeriesDataType.NaFloat64 => Bind<NaFloat<double>>(),
            SeriesDataType.NaFloat32 => Bind<NaFloat<float>>(),
            SeriesDataType.NaFloat16 => Bind<NaFloat<Half>>(),
            SeriesDataType.NaInt64 => Bind<NaInt<long>>(),
            SeriesDataType.NaUInt64 => Bind<NaInt<ulong>>(),
            SeriesDataType.NaInt32 => Bind<NaInt<int>>(),
            SeriesDataType.NaUInt32 => Bind<NaInt<uint>>(),
            SeriesDataType.NaInt16 => Bind<NaInt<short>>(),
            SeriesDataType.NaUInt16 => Bind<NaInt<ushort>>(),
            SeriesDataType.NaInt8 => Bind<NaInt<sbyte>>(),
            SeriesDataType.NaUInt8 => Bind<NaInt<byte>>(),
            SeriesDataType.NaDateTime64 => Bind<NaInt<DateTime64>>(),
            SeriesDataType.NaDateTime => Bind<NaValue<DateTime>>(),
            SeriesDataType.NaDateTimeOffset => Bind<NaValue<DateTimeOffset>>(),
            SeriesDataType.NaBool => Bind<NaValue<bool>>(),
            SeriesDataType.NaChar => Bind<NaValue<char>>(),
            SeriesDataType.NaString => Bind<NaValue<string>>(),
            SeriesDataType.Int128 => Bind<Int128>(),
            SeriesDataType.UInt128 => Bind<UInt128>(),
            SeriesDataType.NaInt128 => Bind<NaInt<Int128>>(),
            SeriesDataType.NaUInt128 => Bind<NaInt<UInt128>>(),
            SeriesDataType.Decimal => Bind<decimal>(),
            SeriesDataType.NaDecimal => Bind<NaValue<decimal>>(),
            _ => throw new NotSupportedException($"Unsupported type for '{input.Name}'."),
        };
    }

    private abstract class Column
    {
        internal abstract int Size { get; }
        internal abstract ReadOnlySeries Mix(int query, bool included, int first, int length);
    }

    private sealed class TypedColumn<T>(string name, IReadOnlySeries<T> reference, IReadOnlySeries<T> rows) : Column
        where T : IEquatable<T>
    {
        internal override int Size => Unsafe.SizeOf<T>();

        internal override ReadOnlySeries Mix(int query, bool included, int first, int length)
        {
            if (!included)
            {
                // Borrow a slice from either built-in frame type. A custom series may expose only a span.
                return reference switch
                {
                    ReadOnlySeries<T> series => series.Slice(first, length),
                    Series<T> series => new ReadOnlySeries<T>(series.AsMemory().Slice(first, length), name),
                    _ => new ReadOnlySeries<T>(reference.AsReadOnlySpan().Slice(first, length).ToArray(), name),
                };
            }

            var values = new T[length];
            Array.Fill(values, rows[query]);
            return new ReadOnlySeries<T>(values, name);
        }
    }
}
