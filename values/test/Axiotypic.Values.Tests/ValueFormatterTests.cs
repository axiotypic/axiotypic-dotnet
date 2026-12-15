// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Values.Primitives;

namespace Axiotypic.Values.Tests;

public class ValueFormatterTests
{
    [Fact]
    public void TryFormat_NoFormat_WritesUnderlyingValue()
    {
        var id = Identifier.New();
        Span<char> buffer = stackalloc char[Identifier.MaxSerializedCharLength];

        Assert.True(ValueFormatter.TryFormat<Identifier, AsciiString>(id, buffer, out var written));
        Assert.True(written > 0);
    }

    [Fact]
    public void TryFormat_WithFormat_WritesUnderlyingValue()
    {
        var id = Identifier.New();
        Span<char> buffer = stackalloc char[Identifier.MaxSerializedCharLength];

        Assert.True(ValueFormatter.TryFormat<Identifier, AsciiString>(id, buffer, out var written, default, null));
        Assert.True(written > 0);
    }

    [Fact]
    public void TryFormat_BufferTooSmall_ReturnsFalse()
    {
        var id = Identifier.New();
        Span<char> buffer = stackalloc char[1];

        Assert.False(ValueFormatter.TryFormat<Identifier, AsciiString>(id, buffer, out var written));
        Assert.Equal(0, written);
    }

    [Fact]
    public void Format_ReturnsString()
    {
        var id = Identifier.New();
        var formatted = ValueFormatter.Format<Identifier, AsciiString>(id, null, null);
        Assert.Equal(id.ToString(), formatted);
    }

    [Fact]
    public void TryFormatUtf8_WritesUnderlyingValue()
    {
        var id = Identifier.New();
        Span<byte> buffer = stackalloc byte[Identifier.MaxSerializedByteLength];

        Assert.True(ValueFormatter.TryFormat<Identifier, AsciiString>(id, buffer, out var written));
        Assert.True(written > 0);
        Assert.True(ValueFormatter.TryFormat<Identifier, AsciiString>(id, buffer, out written, default, null));
        Assert.True(written > 0);
    }
}
