// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers.Binary;
using System.Diagnostics;
using Axiotypic.DataFrames.Import;
using Axiotypic.Testing;

namespace Axiotypic.DataFrames.Spss.Tests;

public class DamagedFileTests
{
    private const int HeaderSize = 176;

    [Theory]
    [InlineData("survey.sav")]
    [InlineData("survey-uncompressed.sav")]
    [InlineData("wide.sav")]
    [InlineData("haven/multiple-response-sets.sav")]
    public void ACutFileIsRefusedUnlessItHasEveryRow(string name)
    {
        var bytes = Sav.Fixture(name);
        var whole = Sav.Read(bytes);
        for (int length = 0; length < bytes.Length; length++)
        {
            // The header gives the number of rows, so a file that has lost only its end mark is still complete.
            SpssDataset cut;
            try
            {
                cut = Sav.Read(bytes[..length]);
            }
            catch (InvalidDataException)
            {
                continue;
            }

            Assert.InRange(length, bytes.Length - 8, bytes.Length);
            Assert.All(whole.Variables, variable =>
                Assert.Equal(Sav.Values(whole, variable.Name), Sav.Values(cut, variable.Name)));
        }
    }

    // A changed byte can still give a valid file. If not, the error must be one that the documentation lists.
    [Theory]
    [InlineData("survey.sav")]
    [InlineData("survey-uncompressed.sav")]
    [InlineData("haven/multiple-response-sets.sav")]
    public void AChangedByteGivesOnlyADocumentedError(string name) => ChangeEachByte(name);

    [Fact]
    [Trait("Tier", "Slow")]
    public void AChangedByteInALongTextGivesOnlyADocumentedError() => ChangeEachByte("texts.sav");

    private static void ChangeEachByte(string name)
    {
        var bytes = Sav.Fixture(name);
        int refused = 0;
        for (int i = 0; i < bytes.Length; i++)
        {
            byte original = bytes[i];
            foreach (byte value in (byte[])[0, 1, 127, 252, 253, 255, (byte)(original ^ 1), (byte)(original ^ 128)])
            {
                bytes[i] = value;
                try
                {
                    _ = Sav.Read(bytes);
                }
                catch (Exception error) when (error is InvalidDataException or FrameImportException or NotSupportedException)
                {
                    refused++;
                }
            }

            bytes[i] = original;
        }

        Assert.True(refused > 0);
    }

    // Offsets 0, 4 and 12 in the record of the first variable hold its type, its width and its number of missing codes.
    [Fact]
    public void AClaimedLengthDoesNotAllocateMemory()
    {
        var bytes = Sav.Fixture("survey-uncompressed.sav");
        AssertRefusedWithoutAllocating(Changed(bytes, HeaderSize + 12, 250_000_000));
        AssertRefusedWithoutAllocating(Changed(bytes, 80, int.MaxValue));
        AssertRefusedWithoutAllocating(new SavBuilder().Int32(2, 0, 1, 0, 0, 0).Text("N", 8).Int32(1_000_000_000).ToArray());
        AssertRefusedWithoutAllocating(new SavBuilder().Variable("N").Int32(3, int.MaxValue).ToArray());
        AssertRefusedWithoutAllocating(new SavBuilder().Variable("N").Int32(6, int.MaxValue).ToArray());
        AssertRefusedWithoutAllocating(new SavBuilder().Variable("N").Int32(7, 99, int.MaxValue, int.MaxValue).ToArray());
        AssertRefusedWithoutAllocating(new SavBuilder { Rows = int.MaxValue }.Variable("N").EndOfDictionary().ToArray());
        AssertRefusedWithoutAllocating(new SavBuilder { Rows = int.MaxValue, Compression = 1 }.Variable("N").EndOfDictionary().ToArray());
        AssertRefusedWithoutAllocating(new SavBuilder().Variable("N").Int32(7, 16, 8, 2, 1, 0, -1, int.MaxValue).EndOfDictionary().ToArray());
    }

    // Without a check while it reads the variables, the reader allocates about 8 MB for them.
    [Fact]
    public void StopsAtTheColumnLimitWithoutKeepingEveryVariable()
    {
        var file = new SavBuilder { Rows = 0 };
        for (int i = 0; i < 50_000; i++)
        {
            _ = file.Variable($"V{i}");
        }

        byte[] bytes = file.EndOfDictionary().ToArray();
        AssertRefusedWithoutAllocating(bytes, bytes.Length, new() { Limits = new() { MaxColumns = 1 } });
    }

    [Fact]
    public void TheTimeToReadAListOfNamesDoesNotDependOnTheSpacesAfterIt()
    {
        // Looking through the spaces again for each name takes about a minute.
        string names = string.Join('\t', Enumerable.Range(0, 20_000).Select(i => $"V{i}=a{i}"));
        var file = new SavBuilder { Rows = 0 }.Variable("V7").Extension(13, names.PadRight(4_000_000)).EndOfDictionary();
        var watch = Stopwatch.StartNew();
        Assert.Equal("a7", Assert.Single(file.Read().Variables).Name);
        Assert.InRange(watch.Elapsed, TimeSpan.Zero, TimeSpan.FromSeconds(10));
    }

    private static readonly Dictionary<string, Func<SavBuilder, SavBuilder>> Descriptions = new()
    {
        ["no variables"] = file => file.EndOfDictionary(),
        ["two variables with one name"] = file => file.Variable("N").Variable("N").EndOfDictionary(),
        ["a variable with no name"] = file => file.Variable("").EndOfDictionary(),
        ["a text without its other cells"] = file => file.Int32(2, 9, 0, 0, 0, 0).Text("T", 8).EndOfDictionary(),
        ["a cell that belongs to no text"] = file => file.Variable("N").Int32(2, -1, 0, 0, 0, 0).Text("", 8).EndOfDictionary(),
        ["a text that is too wide"] = file => file.Int32(2, 256, 0, 0, 0, 0).Text("T", 8).EndOfDictionary(),
        ["a flag that is neither 0 nor 1"] = file => file.Int32(2, 0, 2, 0, 0, 0).Text("N", 8).EndOfDictionary(),
        ["a number of missing codes that is not valid"] = file => file.Int32(2, 0, 0, -1, 0, 0).Text("N", 8).Double(0).EndOfDictionary(),
        ["an unknown record"] = file => file.Variable("N").Int32(5).EndOfDictionary(),
        ["labels for no variable"] = file => file.Variable("N").Int32(3, 0).EndOfDictionary(),
        ["a variable list with no labels"] = file => file.Variable("N").Int32(4, 1, 1).EndOfDictionary(),
        ["a negative length"] = file => file.Variable("N").Int32(7, 13, 1, -1).EndOfDictionary(),
        ["two lists of names"] = file => file.Variable("N").Extension(13, "N=a").Extension(13, "N=b").EndOfDictionary(),
        ["a list of names that is not valid"] = file => file.Variable("N").Extension(13, "N").EndOfDictionary(),
        ["one long name for two variables"] = file => file.Variable("N").Variable("M").Extension(13, "N=a\tM=a").EndOfDictionary(),
        ["a long text that is not there"] = file => file.Variable("N").Extension(14, "T=300").EndOfDictionary(),
        ["a long text made of a number"] = file => file.Variable("T", 255).Variable("N").Extension(14, "T=300").EndOfDictionary(),
        ["a long text with a short part"] = file => file.Variable("T", 200).Variable("T0", 48).Extension(14, "T=300").EndOfDictionary(),
        ["a long text that takes the next variable"] = file => file.Variable("T", 255).Variable("NEXT", 80).Extension(14, "T=00260").EndOfDictionary(),
        ["a long text with a last part that is too short"] = file => file.Variable("T", 255).Variable("T0", 1).Extension(14, "T=00260").EndOfDictionary(),
        ["a long text with a last part that has a cell too many"] = file => file.Variable("T", 255).Variable("T0", 9).Extension(14, "T=00258").EndOfDictionary(),
        ["two different numbers of rows"] = file => file.Variable("N").Int32(7, 16, 8, 2, 1, 0, 1, 0).EndOfDictionary(),
        ["a long text with too few parts"] = file => file.Variable("T", 255).Extension(14, "T=300").EndOfDictionary(),
        ["a long text with a width that is not long"] = file => file.Variable("T", 255).Extension(14, "T=252").EndOfDictionary(),
        ["a long text with a width that is not a number"] = file => file.Variable("T", 255).Extension(14, "T=-300").EndOfDictionary(),
    };

    public static TheoryData<string> InvalidDescriptions => [.. Descriptions.Keys];

    [Theory]
    [MemberData(nameof(InvalidDescriptions))]
    public void RefusesAnInvalidDescription(string description)
    {
        var file = Descriptions[description](new SavBuilder { Rows = 0 });
        Assert.Throws<InvalidDataException>(() => file.Read());
    }

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(-1)]
    public void RefusesAWeightThatIsNotANumericVariable(int index)
    {
        var file = new SavBuilder { Rows = 0, Weight = index }.Variable("N").Variable("T", 3).EndOfDictionary();
        Assert.Throws<InvalidDataException>(() => file.Read());
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    public void RefusesARowCountThatDoesNotMatchTheRows(int rows)
    {
        Assert.Throws<InvalidDataException>(() =>
            new SavBuilder { Rows = rows }.Variable("N").EndOfDictionary().Double(1, 2).Read());
        Assert.Throws<InvalidDataException>(() =>
            new SavBuilder { Rows = rows, Compression = 1 }.Variable("N").EndOfDictionary().Bytes(101, 102, 0, 0, 0, 0, 0, 0).Read());
    }

    [Fact]
    public void RefusesMoreAfterTheEndMark()
    {
        var file = new SavBuilder { Compression = 1 }.Variable("N").EndOfDictionary().Bytes(101, 252, 0, 0, 0, 0, 0, 0);
        Assert.Equal([1.0], Sav.Values(file.Read(), "N"));
        Assert.Throws<InvalidDataException>(() => file.Bytes(101, 0, 0, 0, 0, 0, 0, 0).Read());
        Assert.Throws<InvalidDataException>(() => new SavBuilder { Compression = 1 }.Variable("N").EndOfDictionary()
            .Bytes(101, 252, 0, 101, 0, 0, 0, 0).Read());
    }

    [Theory]
    [InlineData(0, 254)]
    [InlineData(1, 255)]
    [InlineData(1, 102)] // The bytes of the number 2 are valid ASCII, so only the code shows the fault.
    public void RefusesACodeOfTheWrongType(int cell, byte code)
    {
        byte[] codes = [101, 254, 252, 0, 0, 0, 0, 0];
        codes[cell] = code;
        Assert.Throws<InvalidDataException>(() =>
            new SavBuilder { Compression = 1 }.Variable("N").Variable("T", 8).EndOfDictionary().Bytes(codes).Read());
    }

    [Fact]
    public void RefusesAFileThatMayHaveBeenCutUnlessTheCallerAllowsIt()
    {
        var options = new SpssOptions { AllowUnknownRowCount = true };
        var plain = new SavBuilder().Variable("N").Variable("M").EndOfDictionary().Double(1, 2, 3, 4);
        var compressed = new SavBuilder { Compression = 1 }.Variable("N").Variable("M").EndOfDictionary()
            .Bytes(101, 102, 103, 104, 0, 0, 0, 0);
        foreach (var file in (SavBuilder[])[plain, compressed])
        {
            var error = Assert.Throws<InvalidDataException>(() => file.Read());
            Assert.Contains(nameof(SpssOptions.AllowUnknownRowCount), error.Message, StringComparison.Ordinal);
            Assert.Equal([2.0, 4.0], Sav.Values(file.Read(options), "M"));
        }

        Assert.Throws<InvalidDataException>(() => plain.Double(5).Read(options));
    }

    // SPSS writes the count as 64 bits in a record of its own as well.
    [Fact]
    public void UsesTheOtherRowCountIfTheHeaderHasNone()
    {
        var file = new SavBuilder().Variable("N").Int32(7, 16, 8, 2, 1, 0, 2, 0).EndOfDictionary().Double(1, 2);
        Assert.Equal(2, file.Read().Frame.RowCount);
        Assert.Throws<InvalidDataException>(() => file.Double(3).Read());
        var unknown = new SavBuilder { Rows = 1 }.Variable("N").Int32(7, 16, 8, 2, 1, 0, -1, -1).EndOfDictionary().Double(1);
        Assert.Equal(1, unknown.Read().Frame.RowCount);
    }

    // The last row has 48 bytes, and offset 80 holds the number of rows in the header.
    [Fact]
    public void RefusesAFileThatLostARowIfOnlyOneOfItsRowCountsIsRight()
    {
        var bytes = Sav.Fixture("survey-uncompressed.sav");
        Assert.Throws<InvalidDataException>(() => Sav.Read(Changed(bytes[..^48], 80, 6)));
    }

    private static byte[] Changed(byte[] bytes, int offset, int value)
    {
        byte[] copy = [.. bytes];
        BinaryPrimitives.WriteInt32LittleEndian(copy.AsSpan(offset), value);
        return copy;
    }

    // The reader holds the file in an array of its own, so allow for one if the file is large.
    private static void AssertRefusedWithoutAllocating(byte[] bytes, long fileSize = 0, SpssOptions? options = null)
    {
        long start = AllocationCounter.Start();
        var error = Record.Exception(() => Sav.Read(bytes, options));
        long allocated = GC.GetAllocatedBytesForCurrentThread() - start;
        Assert.IsType<InvalidDataException>(error);
        Assert.InRange(allocated, 0, fileSize + 1_000_000);
    }
}
