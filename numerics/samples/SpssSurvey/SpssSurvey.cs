#!/usr/bin/env -S dotnet --
#:package Curiosity.SPSS
#:project ../../src/Axiotypic.DataFrames/Axiotypic.DataFrames.csproj
#:property PublishAot=false
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

// PublishAot is off because the SPSS library fails in a program published with Native AOT.

using System.Globalization;
using System.Text;
using Axiotypic;
using Axiotypic.Content;
using Axiotypic.DataFrames;
using Curiosity.SPSS.DataReader;
using Curiosity.SPSS.FileParser;
using Curiosity.SPSS.SpssDataset;

const int MaxFileBytes = 100_000_000;
const int MaxCells = 10_000_000;

// The tests put the data beside the published program. In a checkout the data is beside this file.
var path = args.Length > 0 ? args[0] : Path.Combine(AppContext.BaseDirectory, "survey.sav");
if (args.Length == 0 && !File.Exists(path))
{
    path = Path.Combine((string)AppContext.GetData("EntryPointFileDirectoryPath")!, "survey.sav");
}

// Older files use the code pages of Windows. .NET knows them only after this call.
Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

// Windows can write redirected text in an old code page, which lacks some letters.
Console.OutputEncoding = Encoding.UTF8;
using var page = new ConsoleContentWriter(Console.Out);
try
{
    if (new FileInfo(path).Length > MaxFileBytes)
    {
        throw new InvalidDataException($"It has more than {MaxFileBytes} bytes.");
    }

    var bytes = File.ReadAllBytes(path);
    var (frame, variables) = Read(bytes);
    page.WriteHeading(2, "Answers");
    page.Write(frame);

    // A frame has no place for these two, so a program must keep them beside it.
    page.WriteHeading(2, "Questions");
    page.WriteTable(variables,
        new("Column", variable => variable.Name),
        new("Level", variable => variable.MeasurementType.ToString()),
        new("Question", variable => variable.Label ?? "none"));

    page.WriteHeading(2, "Value labels");
    page.WriteTable(
        from column in frame.OfType<ReadOnlySeries<double>>()
        from label in column.ValueLabels
        select (Column: column.Name, label.Value, label.Label),
        new("Column", row => row.Column), new("Value", row => row.Value), new("Label", row => row.Label));

    if (args.Length == 0)
    {
        var clinic = Col.Named<string>("clinic");
        var satisfaction = Col.Named<double>("satisfaction");
        var reason = Col.Named<NaValue<string>>("satisfaction_reason");
        page.WriteHeading(2, "Satisfaction by clinic");
        page.Write(frame.GroupByColumns(clinic).Summarize(
            Rows.Count().As("people"),
            satisfaction.CountPresent().As("answered"),
            satisfaction.Mean(Missing.Omit).As("mean")));

        page.WriteHeading(2, "Reasons for no answer");
        page.Write(frame.FilterRows(reason.IsPresent()).GroupByColumns(clinic, reason).Summarize(Rows.Count().As("people")));

        // The library's own reader loses the last row of this file and reports no error. The README explains why.
        using var reader = new SpssReader(new MemoryStream(bytes));
        page.WriteLine($"SpssReader alone finds {reader.Records.Count()} of the {frame.RowCount} rows.");
    }

    return 0;
}
catch (Exception e) when (e is IOException or InvalidDataException or SpssFileFormatException or NotSupportedException or ArgumentException)
{
    using var errors = new ConsoleContentWriter(Console.Error);
    errors.WriteLine($"Cannot read {Path.GetFileName(path)}. {(e is EndOfStreamException ? "It ends early." : e.Message)}");
    return 1;
}

static (ReadOnlyDataFrame Frame, IReadOnlyList<Variable> Variables) Read(byte[] bytes)
{
    // The library reads the dictionary: names, questions, labels, formats and missing codes.
    using var file = new MemoryStream(bytes);
    using var parser = new SavFileParser(file);
    parser.ParseMetaData();
    var header = parser.MetaData.HeaderRecord;
    var width = parser.MetaData.VariableRecords.Count;
    if (header.CasesCount < 0)
    {
        throw new InvalidDataException("It does not give its number of rows, so a truncated file would look complete.");
    }

    if ((long)header.CasesCount * width > MaxCells)
    {
        throw new InvalidDataException($"It claims {header.CasesCount} rows, more than the limit of {MaxCells} cells allows.");
    }

    // Read the cells here, because the library's reader can lose or move them. It then turns the bytes into values.
    var rows = new List<object?[]>();
    using var cells = Cells(file, header.Compressed, header.Bias, parser.MetaData.SystemMissingValue).GetEnumerator();
    while (rows.Count < header.CasesCount)
    {
        var record = new byte[width][];
        for (var i = 0; i < width; i++)
        {
            record[i] = cells.MoveNext() ? cells.Current : throw new EndOfStreamException();
        }

        rows.Add([.. parser.RecordToObjects(record)]);
    }

    IReadOnlyList<Variable> variables = [.. parser.Variables];
    var columns = variables.SelectMany(variable => Columns(variable, [.. rows.Select(row => row[variable.Index])]));
    return (ReadOnlyDataFrame.Create([.. columns]), variables);
}

// Each cell has 8 bytes. A compressed file has blocks of 8 one-byte codes, and each block is followed by the cells
// that did not fit in a code.
static IEnumerable<byte[]> Cells(Stream data, bool compressed, double bias, double missing)
{
    while (!compressed)
    {
        yield return Next(data);
    }

    while (true)
    {
        foreach (var code in Next(data))
        {
            switch (code)
            {
                case 0: // Fills the rest of a block.
                    break;
                case 252: // Ends the data.
                    yield break;
                case 253:
                    yield return Next(data);
                    break;
                case 254:
                    yield return "        "u8.ToArray();
                    break;
                case 255:
                    yield return BitConverter.GetBytes(missing);
                    break;
                default:
                    yield return BitConverter.GetBytes(code - bias);
                    break;
            }
        }
    }
}

static byte[] Next(Stream data)
{
    var cell = new byte[8];
    data.ReadExactly(cell);
    return cell;
}

// One column, and a second with the reason for each missing answer if the survey declares missing codes.
static IEnumerable<ReadOnlySeries> Columns(Variable variable, object?[] cells)
{
    var hasCodes = variable.MissingValueType != MissingValueType.NoMissingValues;
    if (variable.Type == DataType.Text)
    {
        if (hasCodes || variable.ValueLabels.Count > 0)
        {
            throw new NotSupportedException($"This sample does not read the codes of the text column '{variable.Name}'.");
        }

        yield return ReadOnlySeries.Create(Array.ConvertAll(cells, cell => Text(variable, (string)cell!)), variable.Name);
        yield break;
    }

    // GetValue gives null for a gap and for a declared missing code, and turns a date into a DateTime.
    var values = Array.ConvertAll(cells, cell => (object?)variable.GetValue(cell!));
    yield return variable.IsDate()
        ? ReadOnlySeries.Create(Array.ConvertAll(values, value => Date(variable, (DateTime?)value)), variable.Name)
        : ReadOnlySeries.Create(Array.ConvertAll(values, value => (double?)value ?? double.NaN), variable.Name,
            valueLabels: new(variable.ValueLabels.Select(label => ValueLabel.Create(label.Key, label.Value))));

    if (hasCodes)
    {
        yield return ReadOnlySeries.Create(
            [.. cells.Zip(values, (cell, value) => value is null && cell is double code ? Reason(variable, code) : default)],
            variable.Name + "_reason");
    }
}

static NaValue<string> Reason(Variable variable, double code) =>
    variable.ValueLabels.TryGetValue(code, out var label) ? label : code.ToString(CultureInfo.InvariantCulture);

static NaValue<DateOnly> Date(Variable variable, DateTime? value) => value switch
{
    null => NaValue<DateOnly>.Na,
    { TimeOfDay.Ticks: 0 } => DateOnly.FromDateTime(value.Value),
    _ => throw new NotSupportedException($"This sample does not read the time of day in column '{variable.Name}'."),
};

// The library can split a letter in a long text. The replacement character shows that it did.
static string Text(Variable variable, string text) => text.Contains('\uFFFD', StringComparison.Ordinal)
    ? throw new InvalidDataException($"Column '{variable.Name}' has text that cannot be decoded.")
    : text.TrimEnd(' ');
