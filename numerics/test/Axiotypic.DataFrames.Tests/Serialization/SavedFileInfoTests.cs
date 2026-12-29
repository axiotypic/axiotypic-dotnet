// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text;
using Axiotypic.Numerics.Serialization;
using static Axiotypic.DataFrames.Serialization.SavedFileTests;

namespace Axiotypic.DataFrames.Serialization;

public sealed class SavedFileInfoTests
{
    // The end of the manifest: the header length, the header with its padding and the 112 bytes of the manifest.
    private static readonly int s_manifestEnd = 8 + HeaderOf(SmallFile()).Length + 112;

    private const string Plan = """{"format":"axiotypic.analysis-plan","version":2,"id":"p","terms":[["age"]]}""";

    [Theory]
    [InlineData("none", SavedTrainingData.None)]
    [InlineData("derived", SavedTrainingData.Derived)]
    [InlineData("rows", SavedTrainingData.Rows)]
    public void AFileSaysWhatItHolds(string word, SavedTrainingData trainingData)
    {
        var bytes = BuildAround(SmallManifest.Replace("\"none\"", $"\"{word}\"", StringComparison.Ordinal));
        foreach (var seekable in new[] { true, false })
        {
            AssertInfo(("test.model", 2, trainingData, bytes.Length), Describe(bytes, seekable: seekable));
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void NothingAfterTheManifestIsRead(bool seekable)
    {
        var bytes = SmallFile();
        using var stream = new CountingStream(bytes, seekable);
        _ = SavedFileInfo.Read(stream);
        Assert.Equal(s_manifestEnd, stream.BytesRead);
        Assert.True(stream.CanRead);
    }

    [Fact]
    public void TheCallerGoesBackToTheStartOfTheFileBeforeLoading()
    {
        // The file starts after 3 other bytes.
        using var stream = new MemoryStream([1, 2, 3, .. SmallFile()]);
        stream.Position = 3;
        Assert.Equal(SmallFile().Length, SavedFileInfo.Read(stream).Length);
        Assert.Equal(3 + s_manifestEnd, stream.Position);
        stream.Position = 3;
        Assert.Equal(SavedTrainingData.None, SavedFile.Read(stream, s_format, SavedFileLimits.Default).TrainingData);
    }

    [Fact]
    public void AnUnknownFormatAndVersionAreDescribed()
    {
        var bytes = BuildAround("""{"trainingData":"rows","content":{"new":[null],"version":99,"format":"made.up β"}}""");
        AssertInfo(("made.up β", 99, SavedTrainingData.Rows, bytes.Length), Describe(bytes));
        Assert.StartsWith("UnknownFormat. ", LoadError(bytes).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AWrongChecksumIsDescribedOnPurposeBecauseOnlyALoaderChecksIt()
    {
        var bytes = SmallFile();
        bytes[^1] ^= 1;
        AssertInfo(("test.model", 2, SavedTrainingData.None, bytes.Length), Describe(bytes));
        Assert.StartsWith("Damaged. ", LoadError(bytes).Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("{\"array\":\"on\"}", "{\"array\":\"off\"}")]
    [InlineData("{\"array\":\"on\"}", "1")]
    [InlineData("\"on\":", "\"x\":")]
    [InlineData("\"x\":{", "\"new\":null,\"x\":{")]
    public void TheOtherFieldsOfTheContentAreNotChecked(string old, string replacement)
    {
        var bytes = BuildAround(Changed(old, replacement));
        AssertInfo(("test.model", 2, SavedTrainingData.None, bytes.Length), Describe(bytes));
    }

    [Theory]
    [InlineData("\"none\"", "\"some\"", "InvalidValue")]
    [InlineData("\"none\"", "0", "InvalidValue")]
    [InlineData("\"trainingData\":\"none\",", "", "MissingField")]
    [InlineData("\"trainingData\":\"none\",", "\"trainingData\":\"none\",\"author\":\"me\",", "UnknownField")]
    [InlineData("\"trainingData\":\"none\",", "\"trainingData\":\"none\",\"trainingData\":\"none\",", "RepeatedField")]
    [InlineData("\"trainingData\":\"none\",", "\"trainingData\":null,", "InvalidValue")]
    [InlineData("\"content\":", "\"contents\":", "MissingField")]
    [InlineData("\"test.model\"", "\"\\ud800\"", "InvalidText")]
    [InlineData("\"test.model\"", "null", "InvalidValue")]
    [InlineData("\"format\":\"test.model\",", "", "MissingField")]
    [InlineData("\"version\":2,", "", "MissingField")]
    [InlineData("\"version\":2", "\"version\":\"2\"", "InvalidValue")]
    [InlineData("\"version\":2", "\"version\":null", "InvalidValue")]
    [InlineData("{\"array\":\"on\"}", "{\"array\":\"on\"}//", "InvalidJson")]
    [InlineData("{\"array\":\"on\"}", "[[[[[[[[[[[[[[[1]]]]]]]]]]]]]]]", "LimitExceeded")]
    public void ABadManifestFailsLikeALoader(string old, string replacement, string word)
    {
        var bytes = BuildAround(Changed(old, replacement));
        FailsLikeALoader(bytes);
        Fails(word, bytes);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("1.5")]
    [InlineData("99999999999")]
    public void AVersionIsAWholeNumberFromOne(string version)
    {
        var bytes = BuildAround(Changed("\"version\":2", "\"version\":" + version));
        Fails("UnknownVersion", bytes);
        Assert.StartsWith("UnknownVersion. ", LoadError(bytes).Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("\"format\":\"test.model\"", "\"format\":\"test.other\",\"format\":\"test.model\"")]
    [InlineData("\"version\":2", "\"version\":1,\"version\":2")]
    [InlineData("\"version\":2", "\"version\":1,\"\\u0076ersion\":2")]
    public void AFileCannotGiveTwoFormatsOrVersions(string old, string replacement) =>
        Fails("RepeatedField", BuildAround(Changed(old, replacement)));

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AShortFileFailsLikeALoader(bool seekable)
    {
        var bytes = SmallFile();
        for (var length = 0; length < bytes.Length; length++)
        {
            var part = bytes[..length];
            if (seekable || length < s_manifestEnd)
            {
                FailsLikeALoader(part, seekable: seekable);
                Fails("Truncated", part, seekable: seekable);
            }
            else
            {
                // This stream does not know its length, so only a read to the end finds that the file is short.
                AssertInfo(("test.model", 2, SavedTrainingData.None, bytes.Length), Describe(part, seekable: false));
            }
        }

        if (seekable)
        {
            FailsLikeALoader([.. bytes, 0]);
        }
    }

    [Fact]
    public void AChangedBitGivesTheErrorOfALoaderOrIsLeftToTheLoader()
    {
        var bytes = SmallFile();
        var errors = 0;
        for (var i = 0; i < bytes.Length * 8; i++)
        {
            bytes[i / 8] ^= (byte)(1 << (i % 8));
            var error = Record.Exception(() => Describe(bytes));
            var expected = LoadError(bytes).Message;
            if (error is not null)
            {
                Assert.IsType<FormatException>(error);
                Assert.Equal(expected.Split('.')[0], error.Message.Split('.')[0]);
                Assert.InRange(i / 8, 0, s_manifestEnd - 1);
                errors++;
            }

            bytes[i / 8] ^= (byte)(1 << (i % 8));
        }

        // Every change to the length of the header fails. A change to the name of an array, for example, does not.
        Assert.InRange(errors, 64, (s_manifestEnd * 8) - 1);
    }

    [Fact]
    public void ReadingAppliesTheLimitsOfALoader()
    {
        var bytes = SmallFile();
        var header = HeaderOf(bytes).Length;
        var exact = new SavedFileLimits
        {
            MaxFileBytes = bytes.Length,
            MaxHeaderBytes = header,
            MaxManifestBytes = 112,
            MaxArrays = 4,
            MaxDepth = 3,
        };
        Assert.Equal(bytes.Length, Describe(bytes, exact).Length);
        foreach (var limits in new SavedFileLimits[]
        {
            new() { MaxFileBytes = 7 }, new() { MaxFileBytes = bytes.Length - 1 }, new() { MaxHeaderBytes = header - 1 },
            new() { MaxManifestBytes = 111 }, new() { MaxArrays = 3 }, new() { MaxDepth = 2 },
        })
        {
            foreach (var seekable in new[] { true, false })
            {
                Fails("LimitExceeded", bytes, limits, seekable);
                FailsLikeALoader(bytes, limits, seekable);
            }
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void APlanHasNoHeaderSoItIsReadToTheEnd(bool seekable)
    {
        // The second text is longer than the first block of memory.
        foreach (var text in new[] { Plan, Plan.Replace("\"p\"", $"\"{new string('β', 100_000)}\"", StringComparison.Ordinal) })
        {
            var bytes = Encoding.UTF8.GetBytes(text + "\n");
            using var stream = new CountingStream(bytes, seekable);
            AssertInfo(("axiotypic.analysis-plan", 2, null, bytes.Length), SavedFileInfo.Read(stream));
            Assert.Equal(bytes.Length, stream.BytesRead);
        }
    }

    [Theory]
    [InlineData("{\n  \"version\": 99, \"format\": \"made.up\" }")]
    [InlineData("{\r\n\t\"version\": 99, \"format\": \"made.up\", \"new\": null }")]
    public void AnUnknownFormatWithNoHeaderIsDescribed(string text)
    {
        var bytes = Encoding.UTF8.GetBytes(text);
        AssertInfo(("made.up", 99, null, bytes.Length), Describe(bytes));
    }

    [Theory]
    [InlineData("{\"a file that is only JSON\":1}", "MissingField")]
    [InlineData("{\"format\":\"p\",\"version\":\"1.0\"}", "InvalidValue")]
    [InlineData("{\"format\":\"p\",\"version\":0}", "UnknownVersion")]
    [InlineData("{\"format\":\"p\",\"version\":1,\"format\":\"q\"}", "RepeatedField")]
    [InlineData("{\"format\":\"p\",\"version\":1}{}", "InvalidJson")]
    [InlineData("{\"format\":\"p\",\"version\":1", "InvalidJson")]
    [InlineData("{\"format\":\"p\",\"version\":1,\"a\":[[[[[[[[[[[[[[[[1]]]]]]]]]]]]]]]]}", "LimitExceeded")]
    [InlineData("{}", "Truncated")]
    [InlineData("[{\"format\":\"p\",\"version\":1}]", "LimitExceeded")]
    [InlineData("\uFEFF{\"format\":\"p\",\"version\":1}", "LimitExceeded")]
    public void OtherTextFails(string text, string word) => Fails(word, Encoding.UTF8.GetBytes(text));

    [Fact]
    public void AHeaderLengthThatStartsLikeTextIsNotText()
    {
        // The code for { is 123, which is not a multiple of 8.
        byte[] bytes = [(byte)'{', 0, 0, 0, 0, 0, 0, 0, .. SmallFile()[8..]];
        Fails("InvalidLayout", bytes);
        FailsLikeALoader(bytes);
    }

    [Fact]
    public void ThePlanLimitsAreThoseOfTheManifestAndTheFile()
    {
        var bytes = Encoding.UTF8.GetBytes(Plan);
        foreach (var seekable in new[] { true, false })
        {
            Assert.Equal(bytes.Length, Describe(bytes, new SavedFileLimits { MaxManifestBytes = bytes.Length }, seekable).Length);
            Assert.Equal(bytes.Length, Describe(bytes, new SavedFileLimits { MaxFileBytes = bytes.Length }, seekable).Length);
            Fails("LimitExceeded", bytes, new SavedFileLimits { MaxManifestBytes = bytes.Length - 1 }, seekable);
            Fails("LimitExceeded", bytes, new SavedFileLimits { MaxFileBytes = bytes.Length - 1 }, seekable);
            Fails("LimitExceeded", bytes, new SavedFileLimits { MaxManifestBytes = 1 }, seekable);
        }

        // A longer text is not read past the limit, except for the byte that shows it is longer.
        using var stream = new CountingStream(Encoding.UTF8.GetBytes(Plan + new string(' ', 100_000)), seekable: false);
        Assert.Throws<FormatException>(() => SavedFileInfo.Read(stream, new SavedFileLimits { MaxManifestBytes = 90 }));
        Assert.Equal(91, stream.BytesRead);
    }

    [Fact]
    public void AStreamIsNeeded() => Assert.Throws<ArgumentNullException>("source", () => SavedFileInfo.Read(null!));

    /// <summary>Checks that a file gives the same error here as in a loader that knows its format.</summary>
    internal static void FailsLikeALoader(byte[] bytes, SavedFileLimits? limits = null, bool seekable = true) =>
        Assert.Equal(LoadError(bytes, limits, seekable).Message,
            Assert.Throws<FormatException>(() => Describe(bytes, limits, seekable)).Message);

    private static byte[] SmallFile() => Build(SmallHeader, SmallManifest, s_smallData);

    private static string Changed(string old, string replacement)
    {
        var manifest = SmallManifest.Replace(old, replacement, StringComparison.Ordinal);
        Assert.NotEqual(SmallManifest, manifest);
        return manifest;
    }

    private static SavedFileInfo Describe(byte[] bytes, SavedFileLimits? limits = null, bool seekable = true)
    {
        using var stream = Open(bytes, seekable);
        return SavedFileInfo.Read(stream, limits);
    }

    private static FormatException LoadError(byte[] bytes, SavedFileLimits? limits = null, bool seekable = true)
    {
        using var stream = Open(bytes, seekable);
        return Assert.Throws<FormatException>(() => SavedFile.Read(stream, s_format, limits ?? SavedFileLimits.Default));
    }

    private static void Fails(string word, byte[] bytes, SavedFileLimits? limits = null, bool seekable = true)
    {
        var error = Assert.Throws<FormatException>(() => Describe(bytes, limits, seekable));
        Assert.StartsWith(word + ". ", error.Message, StringComparison.Ordinal);
    }

    private static void AssertInfo((string, int, SavedTrainingData?, long) expected, SavedFileInfo info) =>
        Assert.Equal(expected, (info.Format, info.Version, info.TrainingData, info.Length));

    /// <summary>Counts the bytes that a reader takes, and can hide its length like a network connection.</summary>
    private sealed class CountingStream(byte[] bytes, bool seekable) : MemoryStream(bytes)
    {
        public long BytesRead { get; private set; }

        public override bool CanSeek => seekable;

        // A type derived from MemoryStream also gets the reads into a span here.
        public override int Read(byte[] buffer, int offset, int count)
        {
            var read = base.Read(buffer, offset, count);
            BytesRead += read;
            return read;
        }

        public override int ReadByte()
        {
            var value = base.ReadByte();
            BytesRead += value < 0 ? 0 : 1;
            return value;
        }
    }
}
