#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "BuildSpssSurvey.fs"

#I "."
#I "../bin"
#r "System.Numerics.Tensors.dll"
#r "Axiotypic.Core.dll"
#r "Axiotypic.Collections.dll"
#r "Axiotypic.Content.dll"
#r "Axiotypic.Numerics.dll"
#r "Axiotypic.DataFrames.dll"
#r "Curiosity.SPSS.dll"

open System
open System.Globalization
open System.IO
open System.Text
open Axiotypic
open Axiotypic.Content
open Axiotypic.DataFrames
open Curiosity.SPSS.DataReader
open Curiosity.SPSS.FileParser
open Curiosity.SPSS.SpssDataset

let maxFileBytes = 100_000_000L
let maxCells = 10_000_000L

// Each cell has 8 bytes. A compressed file has blocks of 8 one-byte codes, and each block is followed by the cells
// that did not fit in a code.
let cells (data: Stream) compressed bias (missing: float) =
    let next () =
        let cell = Array.zeroCreate<byte> 8
        data.ReadExactly(cell.AsSpan())
        cell

    seq {
        while not compressed do
            next ()

        let mutable more = true

        while more do
            for code in next () do
                if more then
                    match code with
                    | 0uy -> () // Fills the rest of a block.
                    | 252uy -> more <- false // Ends the data.
                    | 253uy -> next ()
                    | 254uy -> "        "B
                    | 255uy -> BitConverter.GetBytes missing
                    | _ -> BitConverter.GetBytes(float code - bias)
    }

// The library can split a letter in a long text. The replacement character shows that it did.
let text (variable: Variable) (cell: obj) =
    let value = string cell

    if value.Contains '\uFFFD' then
        raise (InvalidDataException $"Column '{variable.Name}' has text that cannot be decoded.")

    value.TrimEnd ' '

let date (variable: Variable) (value: obj) =
    match value with
    | :? DateTime as time when time.TimeOfDay = TimeSpan.Zero ->
        NaValue<DateOnly>.op_Implicit(DateOnly.FromDateTime time)
    | :? DateTime ->
        raise (NotSupportedException $"This sample does not read the time of day in column '{variable.Name}'.")
    | _ -> NaValue<DateOnly>.Na

let number (value: obj) =
    match value with
    | :? float as number -> number
    | _ -> nan

let reason (variable: Variable) (cell: obj) (value: obj) =
    match cell, value with
    | (:? float as code), null ->
        match variable.ValueLabels.TryGetValue code with
        | true, label -> NaValue<string>.op_Implicit label
        | _ -> NaValue<string>.op_Implicit(code.ToString CultureInfo.InvariantCulture)
    | _ -> NaValue<string>.Na

// One column, and a second with the reason for each missing answer if the survey declares missing codes.
let columns (variable: Variable) (cells: obj array) : ReadOnlySeries list =
    let hasCodes = variable.MissingValueType <> MissingValueType.NoMissingValues

    if variable.Type = DataType.Text then
        if hasCodes || variable.ValueLabels.Count > 0 then
            raise (NotSupportedException $"This sample does not read the codes of the text column '{variable.Name}'.")

        [ ReadOnlySeries.Create(Array.map (text variable) cells, variable.Name) ]
    else
        // GetValue gives null for a gap and for a declared missing code, and turns a date into a DateTime.
        let values = Array.map variable.GetValue cells

        [
            if variable.IsDate() then
                ReadOnlySeries.Create(Array.map (date variable) values, variable.Name)
            else
                let labels = variable.ValueLabels |> Seq.map (fun label -> ValueLabel.Create(label.Key, label.Value))
                ReadOnlySeries.Create(
                    Array.map number values,
                    variable.Name,
                    valueLabels = ReadOnlyValueLabelCollection<float> labels
                )

            if hasCodes then ReadOnlySeries.Create(Array.map2 (reason variable) cells values, variable.Name + "_reason")
        ]

let read (bytes: byte array) =
    // The library reads the dictionary: names, questions, labels, formats and missing codes.
    use file = new MemoryStream(bytes)
    use parser = new SavFileParser(file)
    parser.ParseMetaData()
    let header = parser.MetaData.HeaderRecord
    let width = parser.MetaData.VariableRecords.Count

    if header.CasesCount < 0 then
        raise (InvalidDataException "It does not give its number of rows, so a truncated file would look complete.")

    if int64 header.CasesCount * int64 width > maxCells then
        let limit = $"more than the limit of {maxCells} cells allows"
        raise (InvalidDataException $"It claims {header.CasesCount} rows, {limit}.")

    // Read the cells here, because the library's reader can lose or move them. It then turns the bytes into values.
    use cells = (cells file header.Compressed header.Bias parser.MetaData.SystemMissingValue).GetEnumerator()

    let nextCell _ = if cells.MoveNext() then cells.Current else raise (EndOfStreamException())

    let rows =
        Array.init header.CasesCount (fun _ -> Array.init width nextCell |> parser.RecordToObjects |> Array.ofSeq)

    let variables = List.ofSeq parser.Variables
    let columns =
        variables
        |> List.collect (fun variable -> columns variable (rows |> Array.map (fun row -> row[variable.Index])))

    ReadOnlyDataFrame.Create(Array.ofList columns), variables

let summarize (page: ContentWriter) (frame: ReadOnlyDataFrame) (bytes: byte array) =
    let clinic = Col.Named<string>("clinic")
    let satisfaction = Col.Named<float>("satisfaction")
    let reason = Col.Named<NaValue<string>>("satisfaction_reason")
    page.WriteHeading(2, "Satisfaction by clinic")
    page.Write(
        frame
            .GroupByColumns(clinic)
            .Summarize(
                Rows.Count().As("people"),
                satisfaction.CountPresent().As("answered"),
                satisfaction.Mean(Missing.Omit).As("mean")
            )
    )

    page.WriteHeading(2, "Reasons for no answer")
    page.Write(frame.FilterRows(reason.IsPresent()).GroupByColumns(clinic, reason).Summarize(Rows.Count().As("people")))

    // The library's own reader loses the last row of this file and reports no error. The README explains why.
    use reader = new SpssReader(new MemoryStream(bytes))
    page.WriteLine $"SpssReader alone finds {Seq.length reader.Records} of the {frame.RowCount} rows."

let arguments = fsi.CommandLineArgs[1..]
let path = if arguments.Length > 0 then arguments[0] else Path.Combine(__SOURCE_DIRECTORY__, "survey.sav")

// Older files use the code pages of Windows. .NET knows them only after this call.
Encoding.RegisterProvider CodePagesEncodingProvider.Instance

// Windows can write redirected text in an old code page, which lacks some letters.
Console.OutputEncoding <- Encoding.UTF8

try
    if FileInfo(path).Length > maxFileBytes then raise (InvalidDataException $"It has more than {maxFileBytes} bytes.")

    let bytes = File.ReadAllBytes path
    let frame, variables = read bytes
    use page = new ConsoleContentWriter(Console.Out)
    page.WriteHeading(2, "Answers")
    page.Write frame

    // A frame has no place for these two, so a program must keep them beside it.
    page.WriteHeading(2, "Questions")
    page.WriteTable(
        variables,
        ContentColumn<Variable>("Column", fun variable -> variable.Name),
        ContentColumn<Variable>("Level", fun variable -> string variable.MeasurementType),
        ContentColumn<Variable>("Question", fun variable -> if isNull variable.Label then "none" else variable.Label)
    )

    let labels =
        [
            for column in Seq.choose tryUnbox<ReadOnlySeries<float>> frame do
                for label in column.ValueLabels do
                    column.Name, label.Value, label.Label
        ]

    page.WriteHeading(2, "Value labels")
    page.WriteTable(
        labels,
        ContentColumn<_>("Column", fun (column, _, _) -> column),
        ContentColumn<_>("Value", fun (_, value, _) -> value),
        ContentColumn<_>("Label", fun (_, _, label) -> label)
    )

    if arguments.Length = 0 then summarize page frame bytes
with
| :? IOException
| :? InvalidDataException
| :? SpssFileFormatException
| :? NotSupportedException
| :? ArgumentException as e ->
    let message = if e :? EndOfStreamException then "It ends early." else e.Message
    use errors = new ConsoleContentWriter(Console.Error)
    errors.WriteLine $"Cannot read {Path.GetFileName path}. {message}"
    exit 1
