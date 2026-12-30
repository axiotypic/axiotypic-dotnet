// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;
using System.Text;

namespace Axiotypic.MachineLearning.Onnx;

/// <summary>Writes the subset of the Protocol Buffers format used by this ONNX exporter.</summary>
/// <remarks>
/// Each field starts with a tag. Its low three bits identify how to read the value and the remaining bits
/// give the field number in the current message. This writer uses type 0 for variable-length integers and
/// type 2 for a byte count followed by that many bytes. Text, nested messages and raw tensor data all use
/// type 2. Repeated fields such as operator inputs use the same tag once per entry, in order.
/// <para>For example, the model starts with the two bytes <c>08 08</c> in hexadecimal.
/// The first encodes field 1 with wire type 0. The second gives the value 8, the ONNX
/// intermediate representation version. See the
/// <see href="https://protobuf.dev/programming-guides/encoding/">Protocol Buffers encoding guide</see>.</para>
/// </remarks>
internal sealed class ProtobufMessage
{
    private const int IntegerType = 0;
    private const int BytesType = 2;

    private readonly ArrayBufferWriter<byte> _content = new();

    /// <summary>Appends an integer field and returns this writer. The exporter uses nonnegative
    /// values for versions, element type codes and fixed dimensions.</summary>
    public ProtobufMessage Add(int field, long value)
    {
        WriteInteger((ulong)(field << 3 | IntegerType));
        WriteInteger((ulong)value);
        return this;
    }

    /// <summary>Appends a byte count followed by a copy of the bytes and returns this writer.</summary>
    public ProtobufMessage Add(int field, ReadOnlySpan<byte> value)
    {
        WriteInteger((ulong)(field << 3 | BytesType));
        WriteInteger((ulong)value.Length);
        _content.Write(value);
        return this;
    }

    /// <summary>Appends UTF-8 text and returns this writer. The prefix counts encoded bytes,
    /// which can differ from the number of characters.</summary>
    public ProtobufMessage Add(int field, string value) => Add(field, Encoding.UTF8.GetBytes(value));

    /// <summary>Appends the nested message and returns this writer. Later changes to the nested
    /// message leave this copy unchanged.</summary>
    public ProtobufMessage Add(int field, ProtobufMessage value) => Add(field, value._content.WrittenSpan);

    /// <summary>Returns an independent copy of the fields written so far, in the order supplied.</summary>
    public byte[] ToArray() => _content.WrittenSpan.ToArray();

    // Seven bits to a byte, lowest first. The top bit says that another byte follows.
    private void WriteInteger(ulong value)
    {
        for (; value > 0x7F; value >>= 7)
        {
            _content.Write([(byte)(value | 0x80)]);
        }

        _content.Write([(byte)value]);
    }
}
