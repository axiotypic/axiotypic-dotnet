// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections;
using System.Data;
using System.Data.Common;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Axiotypic.Numerics;

namespace Axiotypic.DataFrames.Import;

// The rows of a frame as one result set. The base class supplies the async methods, streams and text readers.
[SuppressMessage("Naming", "CA1710:Identifiers should have correct suffix", Justification = "Other readers have this suffix.")]
internal sealed class FrameDataReader : DbDataReader
{
    private readonly OutputColumn[] _columns;
    private readonly int _rowCount;
    private int _row = -1;
    private bool _closed;

    internal FrameDataReader(IReadOnlyDataFrame frame, bool keepNaN)
    {
        var index = new FrameColumnIndex(frame);
        _rowCount = index.RowCount;
        _columns = new OutputColumn[index.Count];
        for (int i = 0; i < _columns.Length; i++)
        {
            var (name, series) = index[i];
            if (string.IsNullOrWhiteSpace(name))
            {
                throw new ArgumentException($"Column {i} has no name.", nameof(frame));
            }

            if (index.TryFind(name, out var match) && match.Second is { } second)
            {
                throw new ArgumentException(
                    $"Columns {match.First} and {second} both have the name '{MessageText.Describe(name)}'.", nameof(frame));
            }

            // Anyone can derive a series from the base class and report a type without supplying values of it.
            if (!Series.OperationsFor(series).Accepts(series))
            {
                throw new ArgumentException(
                    $"Column {i} ('{MessageText.Describe(name)}') reports the type {series.ItemType} but does not supply values of it.",
                    nameof(frame));
            }

            _columns[i] = OutputTypes.TryBind(series, name, keepNaN, out var column)
                ? column
                : throw new ArgumentException(
                    $"Column {i} ('{MessageText.Describe(name)}') holds {series.ItemType}, which has no common database type. "
                    + "Convert the column first, for example to decimal or text.",
                    nameof(frame));
        }
    }

    public override int FieldCount => _columns.Length;
    public override bool HasRows => _rowCount > 0;
    public override bool IsClosed => _closed;
    public override int Depth => 0;
    public override int RecordsAffected => -1;
    public override object this[int ordinal] => GetValue(ordinal);
    public override object this[string name] => GetValue(GetOrdinal(name));

    public override bool Read()
    {
        ThrowIfClosed();
        if (_row < _rowCount)
        {
            _row++;
        }

        return _row < _rowCount;
    }

    public override bool NextResult()
    {
        ThrowIfClosed();
        _row = _rowCount;
        return false;
    }

    public override void Close() => _closed = true;

    public override string GetName(int ordinal) => _columns[ordinal].Name;

    // The contract of the base class: an exact match first, then one without regard to case.
    public override int GetOrdinal(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        int ordinal = Find(StringComparison.Ordinal);
        ordinal = ordinal < 0 ? Find(StringComparison.OrdinalIgnoreCase) : ordinal;
        return ordinal >= 0
            ? ordinal
#pragma warning disable CA2201 // DbDataReader documents this exception, and SqlBulkCopy catches it.
            : throw new IndexOutOfRangeException($"The reader has no column '{MessageText.Describe(name)}'.");
#pragma warning restore CA2201

        int Find(StringComparison comparison) => Array.FindIndex(_columns, column => column.Name.Equals(name, comparison));
    }

    [return: DynamicallyAccessedMembers(OutputColumn.FieldMembers)]
    public override Type GetFieldType(int ordinal) => _columns[ordinal].FieldType;

    public override string GetDataTypeName(int ordinal) => GetFieldType(ordinal).Name;

    [UnconditionalSuppressMessage("ReflectionAnalysis", "IL2111:ReflectionToDynamicallyAccessedMembers",
        Justification = "typeof(Type) is the type of a cell here. Nothing reads its TypeInitializer property.")]
    public override DataTable GetSchemaTable()
    {
        var schema = new DataTable("SchemaTable") { Locale = CultureInfo.InvariantCulture };
        schema.Columns.Add(SchemaTableColumn.ColumnName, typeof(string));
        schema.Columns.Add(SchemaTableColumn.ColumnOrdinal, typeof(int));
        schema.Columns.Add(SchemaTableColumn.ColumnSize, typeof(int));
        schema.Columns.Add(SchemaTableColumn.DataType, typeof(Type));
        schema.Columns.Add(SchemaTableColumn.AllowDBNull, typeof(bool));
        for (int i = 0; i < _columns.Length; i++)
        {
            // The size is unknown. Finding the longest text would mean reading every row.
            schema.Rows.Add(_columns[i].Name, i, -1, _columns[i].FieldType, _columns[i].AllowsNull);
        }

        return schema;
    }

    public override bool IsDBNull(int ordinal) => Current(ordinal).IsNull(_row);

    public override object GetValue(int ordinal)
    {
        var column = Current(ordinal);
        return column.IsNull(_row) ? DBNull.Value : column.GetValue(_row);
    }

    public override int GetValues(object[] values)
    {
        ArgumentNullException.ThrowIfNull(values);
        int count = Math.Min(values.Length, _columns.Length);
        for (int i = 0; i < count; i++)
        {
            values[i] = GetValue(i);
        }

        return count;
    }

    public override T GetFieldValue<T>(int ordinal)
    {
        var column = Current(ordinal);
        if (typeof(T) == typeof(object))
        {
            return (T)GetValue(ordinal);
        }

        if (column.IsNull(_row))
        {
            throw new InvalidCastException(
                $"Row {_row}, column '{MessageText.Describe(column.Name)}' is null. Call IsDBNull before you read a value.");
        }

        // The typed column needs no box. Any other type follows the base class, which casts the boxed value.
        return column is OutputColumn<T> typed ? typed.Read(_row) : (T)column.GetValue(_row);
    }

    public override bool GetBoolean(int ordinal) => GetFieldValue<bool>(ordinal);
    public override byte GetByte(int ordinal) => GetFieldValue<byte>(ordinal);
    public override char GetChar(int ordinal) => GetFieldValue<char>(ordinal);
    public override DateTime GetDateTime(int ordinal) => GetFieldValue<DateTime>(ordinal);
    public override decimal GetDecimal(int ordinal) => GetFieldValue<decimal>(ordinal);
    public override double GetDouble(int ordinal) => GetFieldValue<double>(ordinal);
    public override float GetFloat(int ordinal) => GetFieldValue<float>(ordinal);
    public override Guid GetGuid(int ordinal) => GetFieldValue<Guid>(ordinal);
    public override short GetInt16(int ordinal) => GetFieldValue<short>(ordinal);
    public override int GetInt32(int ordinal) => GetFieldValue<int>(ordinal);
    public override long GetInt64(int ordinal) => GetFieldValue<long>(ordinal);
    public override string GetString(int ordinal) => GetFieldValue<string>(ordinal);

    public override long GetBytes(int ordinal, long dataOffset, byte[]? buffer, int bufferOffset, int length) =>
        throw new NotSupportedException("A data frame has no column of bytes.");

    // As the base class documents, a missing buffer asks for the whole length.
    public override long GetChars(int ordinal, long dataOffset, char[]? buffer, int bufferOffset, int length)
    {
        string text = GetString(ordinal);
        if (buffer is null)
        {
            return text.Length;
        }

        ArgumentOutOfRangeException.ThrowIfNegative(dataOffset);
        ArgumentOutOfRangeException.ThrowIfNegative(length);
        var rest = text.AsSpan((int)Math.Min(dataOffset, text.Length));
        rest = rest[..Math.Min(rest.Length, length)];
        rest.CopyTo(buffer.AsSpan(bufferOffset));
        return rest.Length;
    }

    public override IEnumerator GetEnumerator() => new DbEnumerator(this, closeReader: false);

    private OutputColumn Current(int ordinal)
    {
        ThrowIfClosed();
        return (uint)_row < (uint)_rowCount
            ? _columns[ordinal]
            : throw new InvalidOperationException("The reader is not on a row. Call Read, and stop when it returns false.");
    }

    private void ThrowIfClosed()
    {
        if (_closed)
        {
            throw new InvalidOperationException("The reader is closed.");
        }
    }
}
