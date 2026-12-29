// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;
using System.Text;

namespace Axiotypic.MachineLearning.Onnx;

/// <summary>Writes the fields of one protobuf message.</summary>
/// <remarks>
/// An ONNX file needs only two of the encodings in protobuf: integers of variable length, and bytes after their length.
/// Text and nested messages use the second. This class therefore replaces a protobuf package and generated code.
/// </remarks>
internal sealed class ProtobufMessage
{
    private const int IntegerType = 0;
    private const int BytesType = 2;

    private readonly ArrayBufferWriter<byte> _content = new();

    public ProtobufMessage Add(int field, long value)
    {
        WriteInteger((ulong)(field << 3 | IntegerType));
        WriteInteger((ulong)value);
        return this;
    }

    public ProtobufMessage Add(int field, ReadOnlySpan<byte> value)
    {
        WriteInteger((ulong)(field << 3 | BytesType));
        WriteInteger((ulong)value.Length);
        _content.Write(value);
        return this;
    }

    public ProtobufMessage Add(int field, string value) => Add(field, Encoding.UTF8.GetBytes(value));

    public ProtobufMessage Add(int field, ProtobufMessage value) => Add(field, value._content.WrittenSpan);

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
