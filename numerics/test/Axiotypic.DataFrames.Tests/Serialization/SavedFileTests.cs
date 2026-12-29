// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Axiotypic.Numerics.Serialization;

namespace Axiotypic.DataFrames.Serialization;

public sealed class SavedFileTests
{
    internal static readonly SavedFormat s_format = new("test.model", 2, [.. SavedElementType.All]);

    // Written out by hand, so that a change to the layout cannot pass by changing the writer and the reader together.
    internal const string SmallManifest =
        """{"trainingData":"none","content":{"format":"test.model","version":2,"x":{"array":"x"},"on":{"array":"on"}}}""";

    internal const string SmallHeader =
        """{"__metadata__":{"axiotypic":"1"},"manifest":{"dtype":"U8","shape":[112],"data_offsets":[0,112]}""" +
        ""","x":{"dtype":"F64","shape":[1,2],"data_offsets":[112,128]}""" +
        ""","on":{"dtype":"BOOL","shape":[3],"data_offsets":[128,131]}""" +
        ""","sha256":{"dtype":"U8","shape":[32],"data_offsets":[131,163]}}""";

    internal static readonly byte[] s_smallData = [.. Bytes(1.5), .. Bytes(-0.0), 1, 0, 1];

    [Fact]
    public void WriterProducesTheDocumentedBytes()
    {
        var expected = Build(SmallHeader, SmallManifest, s_smallData);
        using var stream = new MemoryStream();
        SavedFile.Write(stream, s_format, SavedTrainingData.None, writer =>
        {
            writer.WriteStartObject();
            s_format.Write(writer);
            SavedJson.WriteReference(writer, "x", "x");
            SavedJson.WriteReference(writer, "on", "on");
            writer.WriteEndObject();
        }, [Of<bool>("on", [true, false, true], 3), Of<double>("x", [1.5, -0.0], 1, 2)],
            SavedFileLimits.Default);

        Assert.Equal(expected, stream.ToArray());
        Assert.True(stream.CanWrite);

        var file = Read(expected);
        Assert.Equal(SavedTrainingData.None, file.TrainingData);
        Assert.Equal([1.5, -0.0], file.Values<double>(file.Content.Required("x"), 1, 2).ToArray());
        Assert.True(double.IsNegative(file.Values<double>(file.Content.Required("x"), 1, 2).Span[1]));
        Assert.Equal([true, false, true], file.Values<bool>(file.Content.Required("on"), 3).ToArray());
        Assert.Equal([1, 2], file.Array(file.Content.Required("x")).Shape);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void EveryElementTypeKeepsItsBits(bool seekable)
    {
        SavedArray[] arrays =
        [
            Of<bool>("bool", [true, false, true], 3),
            Of<sbyte>("i8", [sbyte.MinValue, -1, sbyte.MaxValue], 3),
            Of<byte>("u8", [0, 1, byte.MaxValue], 3),
            Of<short>("i16", [short.MinValue, -1, short.MaxValue], 3),
            Of<ushort>("u16", [0, 1, ushort.MaxValue], 3),
            Of<int>("i32", [int.MinValue, -1, int.MaxValue], 3),
            Of<uint>("u32", [0, 1, uint.MaxValue], 3),
            Of<long>("i64", [long.MinValue, -1, long.MaxValue], 3),
            Of<ulong>("u64", [0, 1, ulong.MaxValue], 3),
            Of<Half>("f16", [Half.NegativeZero, Half.Epsilon, BitConverter.UInt16BitsToHalf(0x7E01)], 3),
            Of<float>("f32", [float.NegativeInfinity, float.Epsilon, BitConverter.UInt32BitsToSingle(0x7FC00001)], 3),
            Of<double>("f64", [-0.0, double.Epsilon, BitConverter.UInt64BitsToDouble(0xFFF8000000000001)], 3),
        ];
        Assert.Equal(12, SavedElementType.All.Count);
        var bytes = Save(arrays);

        // Each value starts at a multiple of its own size, so that a program can read it in place.
        using var header = JsonDocument.Parse(HeaderOf(bytes));
        var start = 8 + HeaderOf(bytes).Length;
        Assert.Equal(0, start % 8);
        var sizes = new List<int>();
        foreach (var entry in header.RootElement.EnumerateObject().Skip(2).SkipLast(1))
        {
            var size = SavedElementType.Find(entry.Value.GetProperty("dtype").GetString()!)!.Size;
            Assert.Equal(0, (start + entry.Value.GetProperty("data_offsets")[0].GetInt64()) % size);
            sizes.Add(size);
        }

        Assert.Equal([8, 8, 8, 4, 4, 4, 2, 2, 2, 1, 1, 1], sizes);

        var file = Read(bytes, seekable: seekable);
        foreach (var array in arrays)
        {
            Assert.Equal(BytesOf(array), BytesOf(file.Array(Reference(file, array.Name))));
        }

        static byte[] BytesOf(SavedArray array)
        {
            using var stream = new MemoryStream();
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            array.Write(new SavedFileOutput(stream, hash));
            return stream.ToArray();
        }
    }

    [Theory]
    [InlineData(1, new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 })]
    [InlineData(2, new byte[] { 2, 1, 4, 3, 6, 5, 8, 7 })]
    [InlineData(4, new byte[] { 4, 3, 2, 1, 8, 7, 6, 5 })]
    [InlineData(8, new byte[] { 8, 7, 6, 5, 4, 3, 2, 1 })]
    public void ByteOrderReversesWithinEachValue(int size, byte[] expected)
    {
        byte[] bytes = [1, 2, 3, 4, 5, 6, 7, 8];
        SavedElementType.ReverseBytes(bytes, size);
        Assert.Equal(expected, bytes);
    }

    [Fact]
    public void ArraysLongerThanOneReadKeepEveryValue()
    {
        var values = Enumerable.Range(0, 300_001).Select(i => i * 0.1).ToArray();
        var bytes = Save(SavedArray.Create<double>("x", values, values.Length));
        foreach (var seekable in new[] { true, false })
        {
            var file = Read(bytes, seekable: seekable);
            Assert.Equal(values, file.Values<double>(Reference(file, "x"), values.Length).ToArray());
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void EveryShortenedFileIsTruncated(bool seekable)
    {
        var bytes = Build(SmallHeader, SmallManifest, s_smallData);
        for (var length = 0; length < bytes.Length; length++)
        {
            Fails("Truncated", bytes[..length], seekable: seekable);
        }

        Fails("TrailingData", [.. bytes, 0], seekable: seekable);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void EveryChangedBitFails(bool seekable)
    {
        var bytes = Build(SmallHeader, SmallManifest, s_smallData);
        for (var i = 0; i < bytes.Length * 8; i++)
        {
            bytes[i / 8] ^= (byte)(1 << (i % 8));
            using var stream = Open(bytes, seekable);
            Assert.Throws<FormatException>(() => SavedFile.Read(stream, s_format, SavedFileLimits.Default));
            bytes[i / 8] ^= (byte)(1 << (i % 8));
        }

        var values = 8 + SmallHeader.Length + Padding(SmallHeader) + 112;
        bytes[values] ^= 1;
        Fails("Damaged", bytes, seekable: seekable);
    }

    [Theory]
    [InlineData("\"on\":{", "\"x\":{", "RepeatedField")]
    [InlineData("\"on\":{", "\"manifest\":{", "RepeatedField")]
    [InlineData("\"on\":{", "\"__metadata__\":{", "RepeatedField")]
    [InlineData("\"on\":{", "\"\\u0078\":{", "RepeatedField")]
    [InlineData("\"on\":{", "\"\":{", "InvalidLayout")]
    [InlineData("\"on\":{", "\"o/n\":{", "InvalidLayout")]
    [InlineData("\"on\":{", "\"\\ud800\":{", "InvalidText")]
    [InlineData("[128,131]", "[129,132]", "InvalidLayout")]
    [InlineData("[128,131]", "[127,130]", "InvalidLayout")]
    [InlineData("[128,131]", "[128,132]", "DimensionMismatch")]
    [InlineData("[128,131]", "[128,131,131]", "InvalidValue")]
    [InlineData("[128,131]", "[128,131.0]", "InvalidValue")]
    [InlineData("[128,131]", "[128,1.31e2]", "InvalidValue")]
    [InlineData("[128,131]", "[128,99999999999999999999]", "InvalidValue")]
    [InlineData("\"shape\":[3]", "\"shape\":[4]", "DimensionMismatch")]
    [InlineData("\"shape\":[3]", "\"shape\":[0]", "InvalidValue")]
    [InlineData("\"shape\":[3]", "\"shape\":[-3]", "InvalidValue")]
    [InlineData("\"shape\":[3]", "\"shape\":[]", "InvalidValue")]
    [InlineData("\"shape\":[3]", "\"shape\":[3,1,1,1,1,1,1,1,1]", "InvalidValue")]
    [InlineData("\"shape\":[3]", "\"shape\":[4294967296,4294967296]", "LimitExceeded")]
    [InlineData("\"shape\":[3]", "\"shape\":[65536,65536,65536,65536,3]", "LimitExceeded")]
    [InlineData("\"shape\":[3]", "\"shape\":[2147483592]", "LimitExceeded")]
    [InlineData("\"shape\":[3]", "\"shape\":[[3]]", "LimitExceeded")]
    [InlineData("\"BOOL\"", "\"bool\"", "UnknownType")]
    [InlineData("\"BOOL\"", "\"C64\"", "UnknownType")]
    [InlineData("\"BOOL\"", "\"System.Boolean\"", "UnknownType")]
    [InlineData("\"BOOL\"", "1", "InvalidValue")]
    [InlineData("\"dtype\":\"BOOL\",", "", "MissingField")]
    [InlineData("\"dtype\":\"BOOL\",", "\"dtype\":null,", "InvalidValue")]
    [InlineData("\"dtype\":\"BOOL\",", "\"dtype\":\"BOOL\",\"dtype\":\"BOOL\",", "RepeatedField")]
    [InlineData("\"dtype\":\"BOOL\",", "\"dtype\":\"BOOL\",\"unit\":1,", "UnknownField")]
    [InlineData("{\"axiotypic\":\"1\"}", "{\"axiotypic\":\"2\"}", "UnknownVersion")]
    [InlineData("{\"axiotypic\":\"1\"}", "{\"axiotypic\":\"2\",\"other\":\"1\"}", "UnknownVersion")]
    [InlineData("{\"axiotypic\":\"1\"}", "{\"axiotypic\":\"1\",\"other\":\"1\"}", "UnknownField")]
    [InlineData("{\"axiotypic\":\"1\"}", "{\"format\":\"pt\"}", "UnknownFormat")]
    [InlineData("\"__metadata__\":{\"axiotypic\":\"1\"},", "", "UnknownFormat")]
    [InlineData("\"manifest\":{", "\"Manifest\":{", "InvalidLayout")]
    [InlineData("\"sha256\":{", "\"sha512\":{", "InvalidLayout")]
    [InlineData("\"sha256\":{\"dtype\":\"U8\"", "\"sha256\":{\"dtype\":\"I8\"", "UnknownType")]
    [InlineData("\"shape\":[32]", "\"shape\":[4,8]", "InvalidLayout")]
    [InlineData("\"shape\":[112]", "\"shape\":[8,14]", "InvalidLayout")]
    [InlineData("\"BOOL\"", "\"BOOL\"/**/", "InvalidJson")]
    [InlineData("\"BOOL\"", "\"BOOL\",", "InvalidJson")]
    public void BadHeadersFail(string old, string replacement, string word)
    {
        var header = SmallHeader.Replace(old, replacement, StringComparison.Ordinal);
        Assert.NotEqual(SmallHeader, header);
        var bytes = Build(header, SmallManifest, s_smallData);
        Fails(word, bytes);
        Fails(word, bytes, seekable: false);
        SavedFileInfoTests.FailsLikeALoader(bytes);
        SavedFileInfoTests.FailsLikeALoader(bytes, seekable: false);
    }

    [Fact]
    public void SmallerValuesCannotComeFirst()
    {
        var header = SmallHeader
            .Replace("\"x\":{\"dtype\":\"F64\",\"shape\":[1,2],\"data_offsets\":[112,128]}", "\"on\":{\"dtype\":\"BOOL\",\"shape\":[3],\"data_offsets\":[112,115]}", StringComparison.Ordinal)
            .Replace("\"on\":{\"dtype\":\"BOOL\",\"shape\":[3],\"data_offsets\":[128,131]}", "\"x\":{\"dtype\":\"F64\",\"shape\":[1,2],\"data_offsets\":[115,131]}", StringComparison.Ordinal);
        Fails("InvalidLayout", Build(header, SmallManifest, s_smallData));
    }

    [Fact]
    public void HeadersMustBePaddedAndNotEmpty()
    {
        var bytes = Build(SmallHeader, SmallManifest, s_smallData);
        Fails("InvalidLayout", [.. BitConverter.GetBytes(0L), .. bytes[8..]]);
        Fails("InvalidLayout", [.. BitConverter.GetBytes((long)HeaderOf(bytes).Length - 1), .. bytes[8..]]);
        Fails("InvalidJson", [.. BitConverter.GetBytes(8L), .. "        "u8]);
        Fails("InvalidText", [.. BitConverter.GetBytes(8L), .. "{\"a\":\""u8, 0xFF, 0xFF]);
        Fails("LimitExceeded", "{\"a file that is only JSON\":1}"u8.ToArray());
        Fails("LimitExceeded", [.. Enumerable.Repeat((byte)0xFF, 8)]);
    }

    [Theory]
    [InlineData(2)]
    [InlineData(255)]
    public void TrueOrFalseMustBeZeroOrOne(byte value) =>
        Fails("InvalidValue", Build(SmallHeader, SmallManifest, [.. s_smallData[..^1], value]));

    [Theory]
    [InlineData("\"none\"", "\"some\"", "InvalidValue")]
    [InlineData("\"none\"", "0", "InvalidValue")]
    [InlineData("\"trainingData\":\"none\",", "", "MissingField")]
    [InlineData("\"trainingData\":\"none\",", "\"trainingData\":\"none\",\"author\":\"me\",", "UnknownField")]
    [InlineData("\"trainingData\":\"none\",", "\"trainingData\":\"none\",\"trainingData\":\"none\",", "RepeatedField")]
    [InlineData("\"trainingData\":\"none\",", "\"trainingData\":null,", "InvalidValue")]
    [InlineData("\"test.model\"", "\"test.other\"", "UnknownFormat")]
    [InlineData("\"test.model\"", "\"\\ud800\"", "InvalidText")]
    [InlineData("\"version\":2", "\"version\":3", "UnknownVersion")]
    [InlineData("\"version\":2", "\"version\":0", "UnknownVersion")]
    [InlineData("\"version\":2", "\"version\":3,\"new\":1", "UnknownVersion")]
    [InlineData("\"version\":2", "\"version\":99999999999", "UnknownVersion")]
    [InlineData("\"version\":2", "\"version\":\"2\"", "InvalidValue")]
    [InlineData("\"version\":2,", "", "MissingField")]
    [InlineData("{\"array\":\"on\"}", "{\"array\":\"off\"}", "InvalidReference")]
    [InlineData("{\"array\":\"on\"}", "{\"array\":\"x\"}", "InvalidReference")]
    [InlineData("{\"array\":\"on\"}", "{\"array\":\"manifest\"}", "InvalidReference")]
    [InlineData("{\"array\":\"on\"}", "1", "InvalidReference")]
    [InlineData("{\"array\":\"on\"}", "{\"array\":\"on\",\"name\":\"on\"}", "UnknownField")]
    [InlineData("{\"array\":\"on\"}", "{\"array\":1}", "InvalidValue")]
    [InlineData("{\"array\":\"on\"}", "{\"array\":\"on\"}//", "InvalidJson")]
    [InlineData("{\"array\":\"on\"}", "[[[[[[[[[[[[[[[1]]]]]]]]]]]]]]]", "LimitExceeded")]
    public void BadManifestsFail(string old, string replacement, string word)
    {
        var manifest = SmallManifest.Replace(old, replacement, StringComparison.Ordinal);
        Assert.NotEqual(SmallManifest, manifest);
        Fails(word, BuildAround(manifest));
    }

    [Fact]
    public void ByteOrderMarksAndBadTextFail()
    {
        Fails("InvalidJson", BuildAround("\uFEFF" + SmallManifest));
        var bytes = BuildAround(SmallManifest.Replace("test.model", "test.mod??", StringComparison.Ordinal));
        bytes.AsSpan().Replace((byte)'?', (byte)0xFF);
        Fails("InvalidText", bytes);
    }

    [Fact]
    public void TheFileLimitAppliesBeforeReadingTheHeader()
    {
        var prefix = new byte[8];
        BinaryPrimitives.WriteInt64LittleEndian(prefix, 64);
        var limits = new SavedFileLimits { MaxFileBytes = 71 };

        // The length alone puts the header and its prefix over the limit, even on a stream of unknown length.
        Fails("LimitExceeded", prefix, limits);
        Fails("LimitExceeded", prefix, limits, seekable: false);
    }

    [Fact]
    public void LengthsAreCheckedBeforeMemoryIsAllocated()
    {
        // The header asks for 8 GiB, and the stream has only the header and the manifest.
        const int count = 1 << 30;
        var end = 112 + (8L * count);
        var header = SmallHeader
            .Replace("\"shape\":[1,2],\"data_offsets\":[112,128]", $"\"shape\":[{count}],\"data_offsets\":[112,{end}]", StringComparison.Ordinal)
            .Replace("[128,131]", $"[{end},{end + 3}]", StringComparison.Ordinal)
            .Replace("[131,163]", $"[{end + 3},{end + 35}]", StringComparison.Ordinal);
        var bytes = Build(header, SmallManifest, []);
        var limits = new SavedFileLimits { MaxFileBytes = long.MaxValue };
        Fails("LimitExceeded", bytes);
        Fails("LimitExceeded", bytes, seekable: false);
        Fails("Truncated", bytes, limits);

        // The first call also compiles the code that it measures.
        Fails("Truncated", bytes, limits, seekable: false);
        var before = GC.GetAllocatedBytesForCurrentThread();
        Fails("Truncated", bytes, limits, seekable: false);
        Assert.InRange(GC.GetAllocatedBytesForCurrentThread() - before, 0, 1 << 20);
    }

    [Fact]
    public void SavingAndLoadingApplyTheSameLimits()
    {
        SavedArray[] arrays = [Of<double>("x", [1.5], 1), Of<int>("y", [1], 1)];
        var bytes = Save(arrays);
        var header = HeaderOf(bytes).Length;
        using var document = JsonDocument.Parse(HeaderOf(bytes));
        var manifest = document.RootElement.GetProperty("manifest").GetProperty("shape")[0].GetInt32();
        var exact = new SavedFileLimits
        {
            MaxFileBytes = bytes.Length,
            MaxHeaderBytes = header,
            MaxManifestBytes = manifest,
            MaxArrays = 4,
            MaxDepth = 4,
        };
        Assert.Equal(bytes, Save(exact, arrays));
        _ = Read(bytes, exact);
        foreach (var limits in new SavedFileLimits[]
        {
            new() { MaxFileBytes = bytes.Length - 1 }, new() { MaxHeaderBytes = header - 1 },
            new() { MaxManifestBytes = manifest - 1 }, new() { MaxArrays = 3 }, new() { MaxDepth = 3 },
        })
        {
            Fails("LimitExceeded", bytes, limits);
            Fails("LimitExceeded", bytes, limits, seekable: false);
            var error = Assert.Throws<NotSupportedException>(() => Save(limits, arrays));
            Assert.StartsWith("LimitExceeded. ", error.Message, StringComparison.Ordinal);
        }

        Assert.Throws<ArgumentOutOfRangeException>(() => new SavedFileLimits { MaxDepth = 0 });
        Assert.Throws<ArgumentOutOfRangeException>(() => new SavedFileLimits { MaxDepth = 257 });
        Assert.Throws<ArgumentOutOfRangeException>(() => new SavedFileLimits { MaxFileBytes = -1 });
    }

    [Fact]
    public void NothingIsWrittenWhenSavingFails()
    {
        var x = Of<double>("x", [1.5], 1);
        var doubles = new SavedFormat("test.model", 1, SavedElementType.Float64);
        SavedFails<NotSupportedException>("UnknownType", doubles, _ => { }, Of<float>("y", [1f], 1));
        SavedFails<NotSupportedException>("InvalidReference", doubles, _ => { }, x);
        SavedFails<NotSupportedException>("InvalidValue", doubles, writer => SavedJson.WriteFiniteNumber(writer, "a", double.NaN));
        SavedFails<ArgumentException>("Give each array", doubles, writer => SavedJson.WriteReference(writer, "a", "x"), x, x);

        foreach (var name in new[] { "", "manifest", "sha256", "__metadata__", "β", "a/b", new string('a', 201) })
        {
            Assert.Throws<ArgumentException>(() => Of<double>(name, [1.5], 1));
        }

        Assert.Throws<ArgumentException>(() => Of<double>("x", [1.5], 2));
        Assert.Throws<ArgumentException>(() => SavedArray.Create<double>("x", new double[1]));
        Assert.Throws<ArgumentException>(() => Of<double>("x", [], 0));
        Assert.Throws<ArgumentException>(() => Of<double>("x", [1.5], 1, 1, 1, 1, 1, 1, 1, 1, 1));
        Assert.Throws<ArgumentException>(() => Of<char>("x", ['a'], 1));

        static void SavedFails<TException>(string start, SavedFormat format, Action<Utf8JsonWriter> write, params SavedArray[] arrays)
            where TException : Exception
        {
            using var stream = new MemoryStream();
            var error = Assert.Throws<TException>(() => SavedFile.Write(stream, format, SavedTrainingData.None, writer =>
            {
                writer.WriteStartObject();
                format.Write(writer);
                write(writer);
                writer.WriteEndObject();
            }, arrays, SavedFileLimits.Default));
            Assert.StartsWith(start, error.Message, StringComparison.Ordinal);
            Assert.Equal(0, stream.Length);
        }
    }

    [Theory]
    [InlineData("test.model", 2, "UnknownType")]
    [InlineData("test.model", 1, "UnknownVersion")]
    [InlineData("test.other", 2, "UnknownFormat")]
    public void TheFormatAndVersionAreCheckedBeforeTheTypesThatTheFormatUses(string name, int version, string word)
    {
        // The file has an array of true and false values. Another format, or a later version, can use that type.
        var doubles = new SavedFormat(name, version, SavedElementType.Float64);
        using var stream = Open(Build(SmallHeader, SmallManifest, s_smallData), seekable: false);
        var error = Assert.Throws<FormatException>(() => SavedFile.Read(stream, doubles, SavedFileLimits.Default));
        Assert.StartsWith(word + ". ", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ArraysMustHaveTheTypeAndShapeThatTheFormatExpects()
    {
        var file = Read(Build(SmallHeader, SmallManifest, s_smallData));
        var x = file.Content.Required("x");
        Assert.StartsWith("UnknownType. ", Assert.Throws<FormatException>(() => file.Values<float>(x, 1, 2)).Message, StringComparison.Ordinal);
        Assert.StartsWith("DimensionMismatch. ", Assert.Throws<FormatException>(() => file.Values<double>(x, 2, 1)).Message, StringComparison.Ordinal);
        Assert.StartsWith("DimensionMismatch. ", Assert.Throws<FormatException>(() => file.Values<double>(x, 2)).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void NumbersKeepTheirBitsAndNonfiniteOnesAreText()
    {
        double[] values = [-0.0, 0, 1, 0.1, 1e16, 1.0 / 3, double.Epsilon, double.MaxValue, -double.MaxValue, 13.644028362727635];
        double[] others = [double.NaN, double.PositiveInfinity, double.NegativeInfinity];
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream, SavedJson.Options))
        {
            writer.WriteStartObject();
            for (var i = 0; i < values.Length; i++)
            {
                SavedJson.WriteFiniteNumber(writer, $"f{i}", values[i]);
                SavedJson.WriteNumber(writer, $"n{i}", values[i]);
            }

            for (var i = 0; i < others.Length; i++)
            {
                SavedJson.WriteNumber(writer, $"o{i}", others[i]);
            }

            writer.WriteEndObject();
        }

        var field = SavedField.Parse(stream.ToArray(), 1, "$", "the test");
        for (var i = 0; i < values.Length; i++)
        {
            Assert.Equal(BitConverter.DoubleToInt64Bits(values[i]), BitConverter.DoubleToInt64Bits(field.Required($"f{i}").FiniteNumber()));
            Assert.Equal(BitConverter.DoubleToInt64Bits(values[i]), BitConverter.DoubleToInt64Bits(field.Required($"n{i}").Number()));
        }

        for (var i = 0; i < others.Length; i++)
        {
            Assert.Equal(others[i], field.Required($"o{i}").Number());
            FieldFails("InvalidValue", "$.o" + i, () => field.Required($"o{i}").FiniteNumber());
        }

        foreach (var text in new[] { "1e999", "-1e999", "\"nan\"", "\"1\"", "true" })
        {
            var bad = SavedField.Parse(Encoding.UTF8.GetBytes($$"""{"a":[{"b":{{text}}}]}"""), 4, "$", "the test");
            FieldFails("InvalidValue", "$.a[0].b", () => bad.Required("a").At(0).Required("b").Number());
        }

        static void FieldFails(string word, string path, Func<object> read)
        {
            var message = Assert.Throws<FormatException>(() => read()).Message;
            Assert.StartsWith(word + ". ", message, StringComparison.Ordinal);
            Assert.Contains(path, message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void IntegersHaveNoFractionExponentOrOverflow()
    {
        var field = SavedField.Parse("""{"a":[18446744073709551615,-128,255,1.0,1e2,"1",256,-1]}"""u8, 2, "$", "the test").Required("a");
        Assert.Equal(ulong.MaxValue, field.At(0).Integer<ulong>());
        Assert.Equal(sbyte.MinValue, field.At(1).Integer<sbyte>());
        Assert.Equal(byte.MaxValue, field.At(2).Integer<byte>());
        Assert.Throws<FormatException>(() => field.At(0).Integer<long>());
        for (var i = 3; i < 8; i++)
        {
            Assert.StartsWith("InvalidValue. ", Assert.Throws<FormatException>(() => field.At(i).Integer<byte>()).Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void TextKeepsPairsAndRejectsHalves()
    {
        SavedJson.CheckText("β 😀 \u0000", "A name");
        foreach (var text in new[] { "\ud800", "a\udc00", "\ud83d\ud83d\ude00" })
        {
            var error = Assert.Throws<NotSupportedException>(() => SavedJson.CheckText(text, "A name"));
            Assert.StartsWith("InvalidText. A name ", error.Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void ErrorsDoNotQuoteUnsafeNames()
    {
        var field = SavedField.Parse("""{"line\nbreak":1}"""u8, 1, "$", "the test");
        var error = Assert.Throws<FormatException>(() => field.CheckObject("a"));
        Assert.Equal("UnknownField. Unknown field '?' at $.", error.Message);
    }

    [Fact]
    public void ErrorsNamePlacesInNestedValues()
    {
        var field = SavedField.Parse("""{"a":[0,[{"b":{"c":[1,2]}}]]}"""u8, 6, "$.content", "the test");
        var item = field.Required("a").At(1).At(0);
        Assert.Equal("$.content", field.Path);
        Assert.Equal("$.content.a[1][0]", item.Path);
        Assert.Equal("$.content.a[1][0].b", item.Required("b").Path);
        Assert.Equal("$.content.a[1][0].b.c[1]", item.Required("b").Required("c").At(1).Path);
        Assert.Equal("$.content.a[1][0].b", Assert.Single(item.Members()).Field.Path);
    }

    [Fact]
    public void LongNamesDoNotMultiplyTheMemoryThatAManifestNeeds()
    {
        const int fields = 10_000;
        const int levels = 13;
        var names = string.Concat(Enumerable.Repeat($"{{\"{new string('a', 200)}\":", levels));
        var values = string.Join(',', Enumerable.Repeat("\"b\":1", fields));
        var manifest = Encoding.UTF8.GetBytes(
            $$$"""{"trainingData":"none","content":{"format":"test.model","version":2,"x":{{{names}}}{{{{values}}}}{{{new string('}', levels)}}}}}""");

        var before = GC.GetAllocatedBytesForCurrentThread();
        _ = SavedManifest.Parse(manifest, s_format, [], SavedFileLimits.Default);

        // The parser needs up to about 25 times the text. A path for each field would need more than 800 times.
        Assert.InRange(GC.GetAllocatedBytesForCurrentThread() - before, 0, 100L * manifest.Length);
    }

    private static SavedArray Of<T>(string name, T[] values, params int[] shape) where T : unmanaged =>
        SavedArray.Create<T>(name, values, shape);

    private static byte[] Save(params SavedArray[] arrays) => Save(SavedFileLimits.Default, arrays);

    private static byte[] Save(SavedFileLimits limits, params SavedArray[] arrays)
    {
        using var stream = new MemoryStream();
        SavedFile.Write(stream, s_format, SavedTrainingData.Rows, writer =>
        {
            writer.WriteStartObject();
            s_format.Write(writer);
            writer.WriteStartArray("arrays");
            foreach (var array in arrays)
            {
                writer.WriteStartObject();
                writer.WriteString("array", array.Name);
                writer.WriteEndObject();
            }

            writer.WriteEndArray();
            writer.WriteEndObject();
        }, arrays, limits);
        return stream.ToArray();
    }

    private static SavedField Reference(SavedFile file, string name)
    {
        var arrays = file.Content.Required("arrays");
        return Enumerable.Range(0, arrays.Count()).Select(arrays.At).Single(item => item.ArrayName() == name);
    }

    private static SavedFile Read(byte[] bytes, SavedFileLimits? limits = null, bool seekable = true)
    {
        using var stream = Open(bytes, seekable);
        return SavedFile.Read(stream, s_format, limits ?? SavedFileLimits.Default);
    }

    private static void Fails(string word, byte[] bytes, SavedFileLimits? limits = null, bool seekable = true)
    {
        var error = Assert.Throws<FormatException>(() => Read(bytes, limits, seekable));
        Assert.StartsWith(word + ". ", error.Message, StringComparison.Ordinal);
    }

    internal static Stream Open(byte[] bytes, bool seekable) =>
        seekable ? new MemoryStream(bytes) : new ForwardOnlyStream(bytes);

    internal static ReadOnlyMemory<byte> HeaderOf(byte[] bytes) =>
        bytes.AsMemory(8, (int)BinaryPrimitives.ReadInt64LittleEndian(bytes));

    private static byte[] Bytes(double value)
    {
        var bytes = new byte[8];
        BinaryPrimitives.WriteDoubleLittleEndian(bytes, value);
        return bytes;
    }

    private static int Padding(string text) => (8 - (Encoding.UTF8.GetByteCount(text) % 8)) % 8;

    // Pads both JSON parts and adds the checksum, without the code under test.
    internal static byte[] Build(string header, string manifest, byte[] data)
    {
        var text = Encoding.UTF8.GetBytes(header + new string(' ', Padding(header)));
        var length = new byte[8];
        BinaryPrimitives.WriteInt64LittleEndian(length, text.Length);
        byte[] body = [.. length, .. text, .. Encoding.UTF8.GetBytes(manifest + new string(' ', Padding(manifest))), .. data];
        return [.. body, .. SHA256.HashData(body)];
    }

    // Moves every position in the small header to fit another manifest.
    internal static byte[] BuildAround(string manifest)
    {
        var length = Encoding.UTF8.GetByteCount(manifest) + Padding(manifest);
        var header = Regex.Replace(SmallHeader, "112|128|131|163",
            match => $"{int.Parse(match.Value, CultureInfo.InvariantCulture) - 112 + length}");
        return Build(header, manifest, s_smallData);
    }

    /// <summary>A stream that cannot seek and returns only a few bytes at a time, like a network connection.</summary>
    private sealed class ForwardOnlyStream(byte[] bytes) : MemoryStream(bytes)
    {
        public override bool CanSeek => false;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override long Seek(long offset, SeekOrigin loc) => throw new NotSupportedException();

        public override int Read(Span<byte> buffer) => base.Read(buffer[..Math.Min(buffer.Length, 4093)]);
    }
}
