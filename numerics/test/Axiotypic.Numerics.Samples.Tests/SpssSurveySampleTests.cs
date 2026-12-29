// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers.Binary;
using System.Globalization;
using System.Text.Json;

namespace Axiotypic.Numerics.Samples;

/// <summary>Compares both programs with the values that pyreadstat recorded in <c>survey.json</c>.</summary>
[Trait("Tier", "Functional")]
public sealed class SpssSurveySampleTests
{
    private const string Compressed = "survey.sav";
    private const string Uncompressed = "survey-uncompressed.sav";

    [Fact]
    public async Task BothLanguagesReadTheAnswersAndReasonsThatPyreadstatReads()
    {
        var lines = await BothLanguagesAsync();
        var columns = Reference().GetProperty("columns").EnumerateArray().ToArray();
        var count = columns[0].GetProperty("values").GetArrayLength();
        Assert.Equal(7, count);
        for (var i = 0; i < count; i++)
        {
            Assert.Equal(columns.SelectMany(column => Cells(column, i)), Table(lines, "Answers")[i]);
        }
    }

    [Fact]
    public async Task BothLanguagesKeepTheLabelsQuestionsAndLevels()
    {
        var lines = await BothLanguagesAsync();
        var columns = Reference().GetProperty("columns").EnumerateArray().ToArray();
        Assert.Equal(
            columns.Select(column => new[]
            {
                column.GetProperty("name").GetString()!,
                column.GetProperty("level").GetString()!,
                column.GetProperty("question").GetString() ?? "none",
            }),
            Table(lines, "Questions").Select(row => new[] { row[0], row[1].ToLowerInvariant(), row[2] }));
        Assert.Equal(
            columns.SelectMany(column => column.GetProperty("labels").EnumerateArray().Select(label => new[]
            {
                column.GetProperty("name").GetString()!, Number(label[0]), label[1].GetString()!,
            })),
            Table(lines, "Value labels"));
    }

    [Fact]
    public async Task MissingCodesStayOutOfTheMeanAndKeepTheirReasons()
    {
        var lines = await BothLanguagesAsync();

        // Clinic A answered 1, 5, 98 and 99. With the codes as numbers, its mean would be 50.75.
        var groups = Table(lines, "Satisfaction by clinic");
        Assert.Equal(["A", "4", "2", "3"], groups[0]);
        Assert.Equal(
            Reference().GetProperty("satisfactionByClinic").EnumerateArray().Select(group => new[]
            {
                group.GetProperty("clinic").GetString()!,
                Number(group.GetProperty("people")),
                Number(group.GetProperty("answered")),
                Number(group.GetProperty("mean")),
            }),
            groups);
        Assert.Equal([["A", "Don't know", "1"], ["A", "Refused", "1"]], Table(lines, "Reasons for no answer"));
    }

    /// <summary>If a new version of the library finds all 7 rows, the sample no longer needs to read the cells itself.</summary>
    [Fact]
    public async Task TheReaderOfTheLibraryLosesTheLastRow() =>
        Assert.Contains("SpssReader alone finds 6 of the 7 rows.", await BothLanguagesAsync());

    [Fact]
    public async Task AnUncompressedFileGivesTheSameAnswers()
    {
        // With a path, the programs leave out the summary, which needs the columns of this survey.
        var expected = (await BothLanguagesAsync()).TakeWhile(line => line != "Satisfaction by clinic").Where(HasText).ToArray();
        var path = Path.Combine(SampleProgram.DirectoryFor("SpssSurvey"), Uncompressed);
        foreach (var program in new[] { "SpssSurvey.cs", "SpssSurvey.fsx" })
        {
            var result = await SampleProgram.RunSampleAsync(program, SampleProgram.DefaultLimit, path);
            result.EnsureSuccess();
            Assert.Equal(expected, result.StandardOutput.Split('\n').Where(HasText));
        }
    }

    [Fact]
    public async Task ATruncatedFileFailsWhereverItEnds()
    {
        // The header has 176 bytes. A row of the uncompressed file has six cells of 8 bytes.
        foreach (var length in new Index[] { 0, 100, 176, 400, ^400, ^64, ^16, ^8, ^1 })
        {
            await FailsAsync("SpssSurvey.cs", Compressed, bytes => bytes[..length], "Cannot read ");
        }

        foreach (var length in new Index[] { ^336, ^48, ^8, ^1 })
        {
            await FailsAsync("SpssSurvey.cs", Uncompressed, bytes => bytes[..length], "It ends early.");
        }

        await FailsAsync("SpssSurvey.fsx", Compressed, bytes => bytes[..^1], "It ends early.");
        await FailsAsync("SpssSurvey.fsx", Uncompressed, bytes => bytes[..^48], "It ends early.");
    }

    [Theory]
    [InlineData("SpssSurvey.cs")]
    [InlineData("SpssSurvey.fsx")]
    public async Task AnUnknownOrExcessiveNumberOfRowsFails(string program)
    {
        await FailsAsync(program, Compressed, bytes => WithRows(bytes, -1), "It does not give its number of rows");
        await FailsAsync(program, Compressed, bytes => WithRows(bytes, int.MaxValue), "It claims 2147483647 rows");
    }

    private static byte[] WithRows(byte[] bytes, int count)
    {
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(80), count);
        return bytes;
    }

    private static async Task FailsAsync(string program, string source, Func<byte[], byte[]> damage, string message)
    {
        var token = TestContext.Current.CancellationToken;
        var bytes = damage(await File.ReadAllBytesAsync(Path.Combine(SampleProgram.DirectoryFor("SpssSurvey"), source), token));
        var path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
        try
        {
            await File.WriteAllBytesAsync(path, bytes, token);
            var result = await SampleProgram.RunSampleAsync(program, SampleProgram.DefaultLimit, path);
            Assert.True(result.ExitCode == 1, $"{program} read {bytes.Length} bytes of {source} with exit code {result.ExitCode}.");
            Assert.Contains(message, result.StandardError, StringComparison.Ordinal);
            Assert.Empty(result.StandardOutput);
        }
        finally
        {
            File.Delete(path);
        }
    }

    private static bool HasText(string line) => line.Length > 0;

    private static async Task<string[]> BothLanguagesAsync()
    {
        var lines = await SampleProgram.OutputAsync("SpssSurvey.cs");
        Assert.Equal(lines, await SampleProgram.OutputAsync("SpssSurvey.fsx"));
        return lines;
    }

    private static JsonElement Reference() => JsonElement.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "survey.json")));

    /// <summary>The cell of one column in one row, and its reason if any answer in the column has a missing code.</summary>
    private static IEnumerable<string> Cells(JsonElement column, int row)
    {
        var codes = column.GetProperty("codes").EnumerateArray().ToArray();
        var values = column.GetProperty("values").EnumerateArray().ToArray();
        var isNumber = codes.Any(code => code.ValueKind == JsonValueKind.Number);
        yield return values[row].ValueKind switch
        {
            JsonValueKind.Null => isNumber ? "NaN" : "NA",
            JsonValueKind.Number => Number(values[row]),
            _ => values[row].GetString()!,
        };
        if (codes.Zip(values, IsReason).Any(found => found))
        {
            var labels = column.GetProperty("labels").EnumerateArray();
            yield return IsReason(codes[row], values[row])
                ? labels.Where(label => label[0].GetDouble() == codes[row].GetDouble()).Select(label => label[1].GetString()!)
                    .SingleOrDefault(Number(codes[row]))
                : "NA";
        }
    }

    private static bool IsReason(JsonElement code, JsonElement value) =>
        code.ValueKind != JsonValueKind.Null && value.ValueKind == JsonValueKind.Null;

    /// <summary>The rows of the table under a heading, without its header.</summary>
    private static string[][] Table(string[] lines, string heading) =>
        [.. lines.SkipWhile(line => line != heading).Skip(5).TakeWhile(line => line.Length > 0)
            .Select(line => line.Split("  ", StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))];

    private static string Number(JsonElement value) => value.GetDouble().ToString("G6", CultureInfo.InvariantCulture);
}
