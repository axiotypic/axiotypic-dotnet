// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using Axiotypic.Values.TestValues;

namespace Axiotypic.Values;

/// <summary>
/// Checks default-value handling with and without <see cref="ValueAttribute.RejectDefault"/>.
/// </summary>
public class DefaultGuardTests
{
    [Fact]
    public void Guarded_code_still_converts_implicitly()
    {
        var code = GuardedCode.FromValue((AsciiChar3)"usd");
        AsciiChar3 previous = code;
        Assert.True(code.TryGetValue(out var raw));
        Assert.Equal((AsciiChar3)"USD", raw);
        Assert.Equal(previous, raw);

        Assert.False(GuardedCode.TryFromValue((AsciiChar3)"ZZZ", out var invalid));
        Assert.False(invalid.TryGetValue(out raw));
        Assert.Equal(default, raw);
        AssertCodeSerialization(code);
    }

    [Fact]
    public void Guarded_code_with_explicit_conversion_uses_the_same_checks()
    {
        var code = ExplicitCode.FromValue((AsciiChar3)"usd");
        Assert.True(code.TryGetValue(out var raw));
        Assert.Equal((AsciiChar3)"USD", raw);
        Assert.Equal((AsciiChar3)code, raw);
        Assert.Null(typeof(ExplicitCode).GetMethod("op_Implicit"));

        Assert.False(ExplicitCode.TryFromValue((AsciiChar3)"ZZZ", out var invalid));
        Assert.False(invalid.TryGetValue(out raw));
        Assert.Equal(default, raw);
        AssertCodeSerialization(code);
    }

    private static void AssertCodeSerialization<T>(T code)
        where T : struct, IComparableValue<T, AsciiChar3>, IUtf8SpanSerializable<T>
    {
        Assert.Equal("\"USD\"", JsonSerializer.Serialize(code));
        Assert.Equal(code, JsonSerializer.Deserialize<T>("\"usd\""));
        _ = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<T>("\"ZZZ\""));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => T.FromValue((AsciiChar3)"ZZZ"));
        _ = Assert.Throws<InvalidOperationException>(() => T.ConvertTo(default));
        _ = Assert.Throws<InvalidOperationException>(() => JsonSerializer.Serialize(default(T)));
        _ = Assert.Throws<InvalidOperationException>(() => JsonSerializer.Serialize(new Dictionary<T, int> { [default] = 1 }));
    }

    [Fact]
    public void Opted_in_type_refuses_to_read_its_invalid_default()
    {
        var uninitialized = default(OneBasedIndex);

        _ = Assert.Throws<InvalidOperationException>(() => uninitialized.ToString());
        _ = Assert.Throws<InvalidOperationException>(() => (int)uninitialized);
        _ = Assert.Throws<InvalidOperationException>(() => uninitialized.TryFormat(new char[11], out _, default, null));
        _ = Assert.Throws<InvalidOperationException>(() => JsonSerializer.Serialize(uninitialized));
    }

    [Fact]
    public void Custom_formatter_writes_the_default_through_the_generated_overloads()
    {
        const string expected = "<uninitialized>";
        var id = default(DiagnosticId);
        Span<char> buffer = stackalloc char[expected.Length];

        Assert.True(id.TryFormat(buffer, out var written));
        Assert.Equal(expected, buffer[..written]);

        buffer.Clear();
        Assert.True(id.TryFormatInvariant(buffer, out written));
        Assert.Equal(expected, buffer[..written]);

        buffer.Clear();
        Assert.True(id.TryFormatInvariant(buffer, out written, "D4"));
        Assert.Equal(expected, buffer[..written]);

        Assert.False(id.TryFormat(buffer[1..], out written));
        Assert.Equal(0, written);
        Assert.False(id.TryFormatInvariant(buffer[1..], out written));
        Assert.Equal(0, written);
    }

    [Fact]
    public void Custom_formatter_for_the_default_leaves_the_other_guards_in_place()
    {
        var id = default(DiagnosticId);

        Assert.False(id.TryGetValue(out _));
        _ = Assert.Throws<InvalidOperationException>(() => (int)id);
        _ = Assert.Throws<InvalidOperationException>(() => id.ToString());
        _ = Assert.Throws<InvalidOperationException>(() => id.ToString("D4", CultureInfo.InvariantCulture));
        _ = Assert.Throws<InvalidOperationException>(() => id.ToStringInvariant());
        _ = Assert.Throws<InvalidOperationException>(() => JsonSerializer.Serialize(id));
    }

    [Fact]
    public void Custom_formatter_for_the_default_still_formats_valid_values()
    {
        var id = DiagnosticId.FromValue(42);
        Span<char> buffer = stackalloc char[4];

        Assert.True(id.TryFormatInvariant(buffer, out var written, "D4"));
        Assert.Equal("0042", buffer[..written]);
        Assert.Equal("0042", id.ToStringInvariant("D4"));
        Assert.Equal("42", JsonSerializer.Serialize(id));
    }

    [Fact]
    public void Opted_in_type_still_compares_and_hashes_its_default()
    {
        var uninitialized = default(OneBasedIndex);

        Assert.Equal(default, uninitialized);
        Assert.NotEqual(OneBasedIndex.FromValue(1), uninitialized);
        Assert.Equal(default(OneBasedIndex).GetHashCode(), uninitialized.GetHashCode());
    }

    [Fact]
    public void Opted_in_type_reads_valid_values()
    {
        var third = OneBasedIndex.FromValue(3);

        Assert.Equal("3", third.ToString());
        Assert.Equal(3, (int)third);
        Assert.Equal("3", JsonSerializer.Serialize(third));
        Assert.Equal(third, JsonSerializer.Deserialize<OneBasedIndex>("3"));
        _ = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<OneBasedIndex>("0"));
    }

    [Fact]
    public void Types_that_do_not_opt_in_read_their_default()
    {
        Assert.Equal("0", default(AgreementLevel).ToString());
        Assert.Equal("0", JsonSerializer.Serialize(default(AgreementLevel)));
        Assert.Equal(0, (int)default(BinaryInt32Value));
    }
}
