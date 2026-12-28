// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Axiotypic.Statistics.Regression;

/// <summary>Builds and opens saved files without the library's own reader and writer.</summary>
internal static class SavedFitFile
{
    public static string Replace(string content, string old, string replacement)
    {
        var changed = content.Replace(old, replacement, StringComparison.Ordinal);
        Assert.NotEqual(content, changed);
        return changed;
    }

    // Builds a file by hand, so that the tests do not depend on the writer. Larger values go first.
    public static byte[] Wrap(string content, Dictionary<string, (Array Values, int[] Shape)> arrays, string trainingData = "none")
    {
        var manifest = Pad($$"""{"trainingData":"{{trainingData}}","content":{{content}}}""");
        var end = manifest.Length;
        var entries = new StringBuilder();
        var data = new List<byte>(manifest);
        foreach (var (name, (values, shape)) in arrays.OrderByDescending(item => SizeOf(item.Value.Values)))
        {
            var bytes = Bytes(values);
            var type = (values is double[]) ? "F64" : (values is float[]) ? "F32" : "I32";
            entries.Append(CultureInfo.InvariantCulture, $$""","{{name}}":{"dtype":"{{type}}","shape":[{{string.Join(',', shape)}}],"data_offsets":[{{end}},{{end + bytes.Length}}]}""");
            end += bytes.Length;
            data.AddRange(bytes);
        }

        var header = Pad($$$"""{"__metadata__":{"axiotypic":"1"},"manifest":{"dtype":"U8","shape":[{{{manifest.Length}}}],"data_offsets":[0,{{{manifest.Length}}}]}{{{entries}}},"sha256":{"dtype":"U8","shape":[32],"data_offsets":[{{{end}}},{{{end + 32}}}]}}""");
        byte[] body = [.. BitConverter.GetBytes((long)header.Length), .. header, .. data];
        return [.. body, .. SHA256.HashData(body)];

        static int SizeOf(Array values) => (values is double[]) ? 8 : 4;

        static byte[] Bytes(Array values) => values switch
        {
            double[] items => [.. items.SelectMany(BitConverter.GetBytes)],
            float[] items => [.. items.SelectMany(BitConverter.GetBytes)],
            _ => [.. ((int[])values).SelectMany(BitConverter.GetBytes)],
        };
    }

    public static byte[] Pad(string text)
    {
        var bytes = Encoding.UTF8.GetBytes(text);
        return [.. bytes, .. Enumerable.Repeat((byte)' ', (8 - (bytes.Length % 8)) % 8)];
    }

    // Reads the content back with a plain JSON parser.
    public static string ContentText(byte[] bytes)
    {
        var header = (int)BinaryPrimitives.ReadInt64LittleEndian(bytes);
        using var layout = JsonDocument.Parse(bytes.AsMemory(8, header));
        var length = layout.RootElement.GetProperty("manifest").GetProperty("shape")[0].GetInt32();
        using var manifest = JsonDocument.Parse(bytes.AsMemory(8 + header, length));
        return manifest.RootElement.GetProperty("content").GetRawText();
    }

    /// <summary>A stream that cannot seek and returns only a few bytes at a time, like a network connection.</summary>
    internal sealed class ForwardOnlyStream(byte[] bytes) : MemoryStream(bytes)
    {
        public override bool CanSeek => false;

        public override long Length => throw new NotSupportedException();

        public override int Read(Span<byte> buffer) => base.Read(buffer[..Math.Min(buffer.Length, 7)]);
    }
}
