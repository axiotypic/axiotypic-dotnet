// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;
using System.Reflection;
using System.Text;
using System.Text.Json;

namespace Axiotypic.DataFrames.Serialization;

/// <summary>
/// The property names and data types of the schema. One that is written as the schema defines it is read without a new
/// string. Any other spelling must give the same text as before, whether it is known or not.
/// </summary>
public class SchemaNameTests
{
    // Reflection finds every constant, so a new one fails here until the reader knows it.
    private static readonly string[] s_names =
    [
        .. new[] { typeof(DataFramePropertyNames), typeof(SeriesDataTypeLabel) }
            .SelectMany(static type => type.GetFields(BindingFlags.Public | BindingFlags.Static))
            .Where(static field => field.IsLiteral)
            .Select(static field => (string)field.GetRawConstantValue()!),
    ];

    [Fact]
    public void Read_NameOfTheSchema_AllocatesNothing()
    {
        Assert.Contains("vec", s_names);
        Assert.Contains("float64", s_names);

        foreach (var name in s_names)
        {
            var json = Pair(name);
            _ = ReadPair(new Utf8JsonReader(json));

            var before = AllocationCounter.Start();
            var read = ReadPair(new Utf8JsonReader(json));
            var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

            Assert.Equal((name, name), read);
            Assert.Equal((name, 0), (name, allocated));
        }
    }

    [Fact]
    public void Read_NameInAnotherSpelling_GivesTheTextAsWritten()
    {
        foreach (var name in s_names)
        {
            List<string> texts = [name.ToUpperInvariant(), name[..^1], name + "0", "_" + name];

            // Texts of the same length that differ in one character.
            for (var i = 0; i < name.Length; i++)
            {
                texts.Add($"{name[..i]}{(char)(name[i] ^ 1)}{name[(i + 1)..]}");
            }

            foreach (var text in texts)
            {
                Assert.Equal((text, text), ReadPair(new Utf8JsonReader(Pair(text))));
            }
        }
    }

    [Fact]
    public void Read_EscapedName_IsDecoded()
    {
        foreach (var name in s_names)
        {
            for (var i = 0; i < name.Length; i++)
            {
                var escaped = $"{name[..i]}\\u{(int)name[i]:x4}{name[(i + 1)..]}";

                Assert.Equal((name, name), ReadPair(new Utf8JsonReader(Pair(escaped))));
            }
        }
    }

    [Fact]
    public void Read_NameSplitBetweenTwoBuffers_IsJoined()
    {
        foreach (var name in s_names)
        {
            var json = Pair(name);

            for (var split = 1; split < json.Length; split++)
            {
                var first = new Segment(json.AsMemory(0, split));
                var last = first.Append(json.AsMemory(split));
                var sequence = new ReadOnlySequence<byte>(first, 0, last, last.Memory.Length);

                Assert.Equal((name, name), ReadPair(new Utf8JsonReader(sequence)));
            }
        }
    }

    // An object with the same text as the name and as the value of its one property.
    private static byte[] Pair(string text)
    {
        return Encoding.UTF8.GetBytes($$"""{"{{text}}":"{{text}}"}""");
    }

    private static (string Property, string Value) ReadPair(Utf8JsonReader reader)
    {
        Assert.True(reader.Read() && reader.Read());
        var property = reader.GetSchemaName();
        Assert.True(reader.Read());
        return (property, reader.GetSchemaName());
    }

    private sealed class Segment : ReadOnlySequenceSegment<byte>
    {
        public Segment(ReadOnlyMemory<byte> bytes)
        {
            Memory = bytes;
        }

        public Segment Append(ReadOnlyMemory<byte> bytes)
        {
            var next = new Segment(bytes) { RunningIndex = RunningIndex + Memory.Length };
            Next = next;
            return next;
        }
    }
}
