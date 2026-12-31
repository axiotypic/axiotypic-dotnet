// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;
using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using Axiotypic.DataFrames;
using Axiotypic.Numerics;

/// <summary>Writes and reads the types in this study as MessagePack, with the property names of the JSON.</summary>
/// <remarks>
/// It holds only what the comparison needs, and is not a format to use. The packed form stores a column of numbers or
/// dates as one block of little-endian values, and a column with categories as the position of each value in them.
/// </remarks>
internal static class MessagePack
{
    public static byte[] Write(ReadOnlyDataFrame frame, bool packed)
    {
        var writer = new Writer(packed);
        writer.Map(1);
        writer.Text("col");
        writer.Array(frame.Count);
        foreach (var column in frame)
        {
            bool categorical = column.IsCategorical;
            writer.Map(categorical ? 3 : 2);
            writer.Text("name");
            writer.Text(column.Name!);
            if (categorical)
            {
                writer.Text("cat");
                writer.Vector<string>("string", [.. ((ReadOnlySeries<string>)column).Categories], writer.Text, 0, static _ => 0);
            }

            writer.Text("vec");
            switch (column)
            {
                case ReadOnlySeries<long> c:
                    writer.Vector("int64", c.AsReadOnlySpan(), writer.Whole, 8, static v => v);
                    break;
                case ReadOnlySeries<int> c:
                    writer.Vector("int32", c.AsReadOnlySpan(), v => writer.Whole(v), 4, static v => v);
                    break;
                case ReadOnlySeries<double> c:
                    writer.Vector("float64", c.AsReadOnlySpan(), writer.Double, 8, BitConverter.DoubleToInt64Bits);
                    break;
                case ReadOnlySeries<NaFloat<double>> c:
                    writer.Vector("na_float64", c.AsReadOnlySpan(), writer.DoubleOrNull, 8,
                        static v => BitConverter.DoubleToInt64Bits((double)v));
                    break;
                case ReadOnlySeries<bool> c:
                    writer.Vector("bool", c.AsReadOnlySpan(), writer.Boolean, 1, static v => v ? 1 : 0);
                    break;
                case ReadOnlySeries<DateOnly> c:
                    writer.Vector("date", c.AsReadOnlySpan(), writer.Date, 4, static v => v.DayNumber);
                    break;
                case ReadOnlySeries<string> c:
                    string[] levels = categorical ? [.. c.Categories] : [];
                    writer.Vector("string", c.AsReadOnlySpan(), writer.Text, categorical ? 1 : 0,
                        v => checked((byte)Array.IndexOf(levels, v)));
                    break;
                default:
                    throw new NotSupportedException();
            }
        }

        return writer.ToArray();
    }

    public static ReadOnlyDataFrame Read(byte[] bytes)
    {
        var reader = new Reader(bytes);
        Reader.Expect(1, reader.Map());
        reader.Expect("col");
        var columns = new ReadOnlySeries[reader.Array()];
        foreach (ref var column in columns.AsSpan())
        {
            int properties = reader.Map();
            reader.Expect("name");
            string name = reader.Text();
            string[]? levels = null;
            if (properties == 3)
            {
                reader.Expect("cat");
                Reader.Expect(3, reader.Map());
                reader.Expect("d");
                reader.Expect("string");
                int count = reader.Length();
                levels = reader.Values(count, static (ref r) => r.Text(), 0, static _ => "");
            }

            reader.Expect("vec");
            Reader.Expect(3, reader.Map());
            reader.Expect("d");
            string type = reader.Text();
            int length = reader.Length();
            column = type switch
            {
                "int64" => new ReadOnlySeries<long>(
                    reader.Values(length, static (ref r) => r.Whole(), 8, static bits => bits), name),
                "int32" => new ReadOnlySeries<int>(
                    reader.Values(length, static (ref r) => checked((int)r.Whole()), 4, static bits => (int)bits), name),
                "float64" => new ReadOnlySeries<double>(
                    reader.Values(length, static (ref r) => r.Double(), 8, BitConverter.Int64BitsToDouble), name),
                "na_float64" => new ReadOnlySeries<NaFloat<double>>(
                    reader.Values(length, static (ref r) => (NaFloat<double>)(r.TryNull() ? double.NaN : r.Double()), 8,
                        static bits => (NaFloat<double>)BitConverter.Int64BitsToDouble(bits)), name),
                "bool" => new ReadOnlySeries<bool>(
                    reader.Values(length, static (ref r) => r.Boolean(), 1, static bits => bits != 0), name),
                "date" => new ReadOnlySeries<DateOnly>(
                    reader.Values(length, static (ref r) => r.Date(), 4, static bits => DateOnly.FromDayNumber((int)bits)), name),
                "string" => new ReadOnlySeries<string>(
                    reader.Values(length, static (ref r) => r.Text(), 1, bits => levels![(int)bits]),
                    name,
                    levels is null ? null : ReadOnlyCategorySet.Create<string>(levels)),
                _ => throw new InvalidDataException(type),
            };
        }

        return ReadOnlyDataFrame.Create(columns);
    }

    // https://github.com/msgpack/msgpack/blob/master/spec.md gives the first byte of each form.
    private sealed class Writer(bool packed)
    {
        private readonly ArrayBufferWriter<byte> _output = new();

        public byte[] ToArray() => _output.WrittenSpan.ToArray();

        public void Map(int count) => Byte((byte)(0x80 | count));

        public void Array(int count) => Header(count, count < 16 ? (byte)(0x90 | count) : null, null, 0xdc, 0xdd);

        public void Boolean(bool value) => Byte(value ? (byte)0xc3 : (byte)0xc2);

        public void Double(double value)
        {
            var span = _output.GetSpan(9);
            span[0] = 0xcb;
            BinaryPrimitives.WriteDoubleBigEndian(span[1..], value);
            _output.Advance(9);
        }

        public void DoubleOrNull(NaFloat<double> value)
        {
            if (double.IsNaN((double)value))
            {
                Byte(0xc0);
            }
            else
            {
                Double((double)value);
            }
        }

        public void Whole(long value)
        {
            var span = _output.GetSpan(9);
            switch (value)
            {
                case < 0: throw new NotSupportedException();
                case < 128: Byte((byte)value); break;
                case <= byte.MaxValue: (span[0], span[1]) = (0xcc, (byte)value); _output.Advance(2); break;
                case <= ushort.MaxValue:
                    span[0] = 0xcd;
                    BinaryPrimitives.WriteUInt16BigEndian(span[1..], (ushort)value);
                    _output.Advance(3);
                    break;
                case <= uint.MaxValue:
                    span[0] = 0xce;
                    BinaryPrimitives.WriteUInt32BigEndian(span[1..], (uint)value);
                    _output.Advance(5);
                    break;
                default:
                    span[0] = 0xcf;
                    BinaryPrimitives.WriteInt64BigEndian(span[1..], value);
                    _output.Advance(9);
                    break;
            }
        }

        public void Text(string value)
        {
            int count = Encoding.UTF8.GetByteCount(value);
            Header(count, count < 32 ? (byte)(0xa0 | count) : null, 0xd9, 0xda, 0xdb);
            Encoding.UTF8.GetBytes(value, _output);
        }

        public void Date(DateOnly value)
        {
            Byte(0xaa);
            value.TryFormat(_output.GetSpan(10), out int written, "O", CultureInfo.InvariantCulture);
            _output.Advance(written);
        }

        /// <summary>Writes a vector. The packed form keeps the lowest <paramref name="width"/> bytes of each value.</summary>
        public void Vector<T>(string type, ReadOnlySpan<T> values, Action<T> write, int width, Func<T, long> getBits)
        {
            Map(3);
            Text("d");
            Text(type);
            Text("l");
            Whole(values.Length);
            Text("v");
            if (!packed || width == 0)
            {
                Array(values.Length);
                foreach (var value in values)
                {
                    write(value);
                }

                return;
            }

            int count = checked(values.Length * width);
            Header(count, null, 0xc4, 0xc5, 0xc6);
            var span = _output.GetSpan(count + 8);
            for (int i = 0; i < values.Length; i++)
            {
                BinaryPrimitives.WriteInt64LittleEndian(span[(i * width)..], getBits(values[i]));
            }

            _output.Advance(count);
        }

        private void Byte(byte value)
        {
            _output.GetSpan(1)[0] = value;
            _output.Advance(1);
        }

        private void Header(int count, byte? tiny, byte? small, byte medium, byte large)
        {
            if (tiny is { } value)
            {
                Byte(value);
                return;
            }

            var span = _output.GetSpan(5);
            if (small is { } first && count <= byte.MaxValue)
            {
                (span[0], span[1]) = (first, (byte)count);
                _output.Advance(2);
            }
            else if (count <= ushort.MaxValue)
            {
                span[0] = medium;
                BinaryPrimitives.WriteUInt16BigEndian(span[1..], (ushort)count);
                _output.Advance(3);
            }
            else
            {
                span[0] = large;
                BinaryPrimitives.WriteInt32BigEndian(span[1..], count);
                _output.Advance(5);
            }
        }
    }

    private delegate T ReadValue<T>(ref Reader reader);

    private ref struct Reader(ReadOnlySpan<byte> input)
    {
        private ReadOnlySpan<byte> _rest = input;

        public int Map() => Byte() & 0x0f;

        public int Array() => Byte() is var first && first >> 4 == 9 ? first & 0x0f : Count(first, 0, 0xdc, 0xdd);

        public string Text()
        {
            byte first = Byte();
            return Encoding.UTF8.GetString(Take(first >> 5 == 5 ? first & 0x1f : Count(first, 0xd9, 0xda, 0xdb)));
        }

        public int Length()
        {
            Expect("l");
            int length = checked((int)Whole());
            Expect("v");
            return length;
        }

        public bool Boolean() => Byte() == 0xc3;

        public double Double()
        {
            Expect(0xcb, Byte());
            return BinaryPrimitives.ReadDoubleBigEndian(Take(8));
        }

        public DateOnly Date() => DateOnly.ParseExact(Text(), "O", CultureInfo.InvariantCulture);

        public bool TryNull()
        {
            bool isNull = _rest[0] == 0xc0;
            _rest = _rest[(isNull ? 1 : 0)..];
            return isNull;
        }

        public long Whole() => Byte() switch
        {
            < 128 and var value => value,
            0xcc => Byte(),
            0xcd => BinaryPrimitives.ReadUInt16BigEndian(Take(2)),
            0xce => BinaryPrimitives.ReadUInt32BigEndian(Take(4)),
            0xcf => BinaryPrimitives.ReadInt64BigEndian(Take(8)),
            _ => throw new InvalidDataException(),
        };

        public T[] Values<T>(int length, ReadValue<T> read, int width, Func<long, T> fromBits)
        {
            var values = new T[length];
            if (_rest[0] is 0xc4 or 0xc5 or 0xc6)
            {
                var bytes = Take(Count(Byte(), 0xc4, 0xc5, 0xc6));
                Expect(checked(length * width), bytes.Length);
                for (int i = 0; i < length; i++)
                {
                    var value = bytes.Slice(i * width, width);
                    values[i] = fromBits(width switch
                    {
                        1 => value[0],
                        4 => BinaryPrimitives.ReadInt32LittleEndian(value),
                        _ => BinaryPrimitives.ReadInt64LittleEndian(value),
                    });
                }

                return values;
            }

            Expect(length, Array());
            foreach (ref var value in values.AsSpan())
            {
                value = read(ref this);
            }

            return values;
        }

        public static void Expect(int expected, int actual)
        {
            if (expected != actual)
            {
                throw new InvalidDataException($"Expected {expected}, not {actual}.");
            }
        }

        public void Expect(string expected)
        {
            if (Text() != expected)
            {
                throw new InvalidDataException($"Expected {expected}.");
            }
        }

        private int Count(byte first, byte small, byte medium, byte large)
        {
            return first == small ? Byte()
                : first == medium ? BinaryPrimitives.ReadUInt16BigEndian(Take(2))
                : first == large ? BinaryPrimitives.ReadInt32BigEndian(Take(4))
                : throw new InvalidDataException();
        }

        private byte Byte() => Take(1)[0];

        private ReadOnlySpan<byte> Take(int count)
        {
            var bytes = _rest[..count];
            _rest = _rest[count..];
            return bytes;
        }
    }
}
