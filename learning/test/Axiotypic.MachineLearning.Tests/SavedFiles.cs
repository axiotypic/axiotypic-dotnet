// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Numerics.Serialization;

namespace Axiotypic.MachineLearning;

/// <summary>Builds and takes apart saved files without the code under test, so that a test can write any content.</summary>
internal static class SavedFiles
{
    public static SavedArray Vector<T>(string name, params T[] values) where T : unmanaged =>
        SavedArray.Create<T>(name, values, values.Length);

    public static void AssertSameBits(double[] expected, double[] actual) =>
        Assert.Equal(expected.Select(BitConverter.DoubleToInt64Bits), actual.Select(BitConverter.DoubleToInt64Bits));

    public static void AssertWord(string word, Action action)
    {
        var error = Assert.Throws<FormatException>(action);
        Assert.StartsWith(word + ". ", error.Message, StringComparison.Ordinal);
    }

    /// <summary>The form of the method that each fitted pipeline has, because no interface covers them all.</summary>
    internal delegate bool TryGetTrainingData(out SavedTrainingData value);

    /// <summary>Checks that a pipeline says before a save what the start of its file then says.</summary>
    public static void AssertForeseesTrainingData(SavedTrainingData expected, TryGetTrainingData tryGet,
        Action<Stream, SavedFileLimits?> save)
    {
        Assert.True(tryGet(out var value));
        Assert.Equal(expected, value);
        using var stream = new MemoryStream();
        save(stream, null);
        stream.Position = 0;
        Assert.Equal(value, SavedFileInfo.Read(stream).TrainingData);
    }

    public static void AssertHasNoSavedForm(TryGetTrainingData tryGet)
    {
        Assert.False(tryGet(out var value));
        Assert.Equal(SavedTrainingData.None, value);
    }

    public static byte[] Wrap(string trainingData, string content, SavedArray[] arrays) =>
        Raw($$"""{"trainingData":"{{trainingData}}","content":{{content}}}""", arrays);

    // Changes some bytes at or after a position, but not the checksum, which then fits the new bytes.
    public static void Change(byte[] bytes, int start, int count, Philox random)
    {
        for (var i = 0; i < count; i++)
        {
            bytes[start + (int)(random.NextDouble() * (bytes.Length - start - 32))] = (byte)(random.NextDouble() * 256);
        }

        SHA256.HashData(bytes.AsSpan(0, bytes.Length - 32), bytes.AsSpan(bytes.Length - 32));
    }

    // Writes a file without any check of the manifest.
    public static byte[] Raw(string manifest, SavedArray[] arrays)
    {
        // The spaces fill up bytes, not chars.
        var text = Encoding.UTF8.GetBytes(manifest + new string(' ', -Encoding.UTF8.GetByteCount(manifest) & 7));
        SavedArray[] ordered = [.. arrays.OrderByDescending(array => array.Type.Size)];
        using var stream = new MemoryStream();
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var output = new SavedFileOutput(stream, hash);
        var header = SavedFileHeader.Write(text.Length, ordered).WrittenSpan;
        output.WriteLength(header.Length);
        output.WriteBytes(header);
        output.WriteBytes(text);
        foreach (var array in ordered)
        {
            array.Write(output);
        }

        output.WriteHash();
        return stream.ToArray();
    }

    public static (JsonObject Manifest, Dictionary<string, SavedArray> Arrays) Parts(byte[] bytes)
    {
        var headerLength = (int)BinaryPrimitives.ReadInt64LittleEndian(bytes);
        var header = JsonNode.Parse(bytes.AsSpan(8, headerLength))!.AsObject();
        var data = bytes.AsMemory(8 + headerLength);
        var arrays = new Dictionary<string, SavedArray>();
        JsonObject? manifest = null;
        foreach (var (name, entry) in header.Skip(1))
        {
            var part = data[(int)entry!["data_offsets"]![0]!..(int)entry["data_offsets"]![1]!].Span;
            var shape = entry["shape"]!.AsArray().Select(length => (int)length!).ToArray();
            if (name == "manifest")
            {
                manifest = JsonNode.Parse(part)!.AsObject();
            }
            else if (name != "sha256")
            {
                arrays.Add(name, (string)entry["dtype"]! switch
                {
                    "F64" => SavedArray.Create<double>(name, Values(part, BinaryPrimitives.ReadDoubleLittleEndian), shape),
                    "I64" => SavedArray.Create<long>(name, Values(part, BinaryPrimitives.ReadInt64LittleEndian), shape),
                    "I32" => SavedArray.Create<int>(name, Values(part, BinaryPrimitives.ReadInt32LittleEndian), shape),
                    _ => SavedArray.Create<byte>(name, part.ToArray(), shape),
                });
            }
        }

        return (manifest!, arrays);

        static T[] Values<T>(ReadOnlySpan<byte> bytes, Func<ReadOnlySpan<byte>, T> read) where T : unmanaged
        {
            var size = SavedElementType.Of<T>().Size;
            var values = new T[bytes.Length / size];
            for (var i = 0; i < values.Length; i++)
            {
                values[i] = read(bytes[(i * size)..]);
            }

            return values;
        }
    }
}
