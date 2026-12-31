// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections;
using System.Data.Common;

namespace Axiotypic.DataFrames.Import;

// A provider that rejects repeated or out-of-order access, untyped getters and the wrong I/O path.
internal sealed class SequentialReader((string Name, Type Type)[] fields, params object?[][] rows) : DbDataReader
{
    private int _position = -1;
    private int _ordinal = -1;
    private bool _canReadValue;
    private bool _closed;

    internal CancellationToken? ExpectedToken { get; init; }
    internal Action? OnRead { get; init; }
    internal Action? OnNullCheck { get; init; }
    internal Action? OnTypeCheck { get; init; }
    internal Action? OnValue { get; init; }
    internal int ReadCalls { get; private set; }
    internal int TypeCalls { get; private set; }
    public override bool IsClosed => _closed;
    public override void Close() => _closed = true;
    public override int FieldCount => fields.Length;
    public override string GetName(int ordinal) => fields[ordinal].Name;

    public override Type GetFieldType(int ordinal)
    {
        if (ReadCalls == 0)
        {
            TypeCalls++;
            return fields[ordinal].Type;
        }

        // A driver such as SQLite can give each value its own type, and loses it once the value is read.
        Assert.Equal(_ordinal, ordinal);
        Assert.True(_canReadValue);
        OnTypeCheck?.Invoke();
        return rows[_position][ordinal]!.GetType();
    }

    public override bool Read() => Advance(null);

    public override Task<bool> ReadAsync(CancellationToken cancellationToken) => Task.FromResult(Advance(cancellationToken));

    private bool Advance(CancellationToken? token)
    {
        Assert.Equal(ExpectedToken, token);
        ReadCalls++;
        OnRead?.Invoke();
        _ordinal = -1;
        return ++_position < rows.Length;
    }

    public override bool IsDBNull(int ordinal) => CheckNull(ordinal, null);

    public override Task<bool> IsDBNullAsync(int ordinal, CancellationToken cancellationToken) =>
        Task.FromResult(CheckNull(ordinal, cancellationToken));

    private bool CheckNull(int ordinal, CancellationToken? token)
    {
        Assert.Equal(ExpectedToken, token);
        Assert.True(ordinal > _ordinal);
        _ordinal = ordinal;
        OnNullCheck?.Invoke();
        _canReadValue = rows[_position][ordinal] is not null;
        return !_canReadValue;
    }

    public override T GetFieldValue<T>(int ordinal) => Value<T>(ordinal, null);

    public override Task<T> GetFieldValueAsync<T>(int ordinal, CancellationToken cancellationToken) =>
        Task.FromResult(Value<T>(ordinal, cancellationToken));

    private T Value<T>(int ordinal, CancellationToken? token)
    {
        Assert.Equal(ExpectedToken, token);
        Assert.Equal(_ordinal, ordinal);
        Assert.True(_canReadValue);
        _canReadValue = false;
        OnValue?.Invoke();
        return Assert.IsType<T>(rows[_position][ordinal]);
    }

    public override bool NextResult() => throw new NotSupportedException();
    public override IEnumerator GetEnumerator() => throw new NotSupportedException();
    public override int Depth => 0;
    public override bool HasRows => rows.Length > 0;
    public override int RecordsAffected => -1;
    public override object this[int ordinal] => throw new NotSupportedException();
    public override object this[string name] => throw new NotSupportedException();
    public override int GetOrdinal(string name) => throw new NotSupportedException();
    public override string GetDataTypeName(int ordinal) => throw new NotSupportedException();
    public override object GetValue(int ordinal) => throw new NotSupportedException();
    public override int GetValues(object[] values) => throw new NotSupportedException();
    public override long GetBytes(int ordinal, long dataOffset, byte[]? buffer, int bufferOffset, int length) => throw new NotSupportedException();
    public override long GetChars(int ordinal, long dataOffset, char[]? buffer, int bufferOffset, int length) => throw new NotSupportedException();
    public override bool GetBoolean(int ordinal) => throw new NotSupportedException();
    public override byte GetByte(int ordinal) => throw new NotSupportedException();
    public override char GetChar(int ordinal) => throw new NotSupportedException();
    public override DateTime GetDateTime(int ordinal) => throw new NotSupportedException();
    public override decimal GetDecimal(int ordinal) => throw new NotSupportedException();
    public override double GetDouble(int ordinal) => throw new NotSupportedException();
    public override float GetFloat(int ordinal) => throw new NotSupportedException();
    public override Guid GetGuid(int ordinal) => throw new NotSupportedException();
    public override short GetInt16(int ordinal) => throw new NotSupportedException();
    public override int GetInt32(int ordinal) => throw new NotSupportedException();
    public override long GetInt64(int ordinal) => throw new NotSupportedException();
    public override string GetString(int ordinal) => throw new NotSupportedException();
}
