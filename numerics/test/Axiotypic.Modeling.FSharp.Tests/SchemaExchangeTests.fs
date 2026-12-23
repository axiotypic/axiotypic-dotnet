// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

/// The F# half of a check that a schema saved in one language gives the same matrix in the other.
/// SchemaExchangeTests.cs in the C# test project is the other half and describes the files.
module Axiotypic.Modeling.FSharp.Tests.SchemaExchangeTests

open System
open System.Collections.Generic
open System.Diagnostics
open System.IO
open Axiotypic.Modeling
open Axiotypic.Numerics
open Axiotypic.Numerics.Serialization
open Xunit

[<Literal>]
let private FolderVariable = "AXIOTYPIC_SCHEMA_EXCHANGE"

let private sharedFolder () = Option.ofObj (Environment.GetEnvironmentVariable FolderVariable)

let private inTemporaryFolder test =
    let folder = Directory.CreateTempSubdirectory "axiotypic-schema-"

    try
        test folder.FullName
    finally
        folder.Delete true

let private inFolder test =
    match sharedFolder () with
    | Some folder -> test folder
    | None -> inTemporaryFolder test

let private frame (series: ReadOnlySeries array) = ReadOnlyDataFrame.Create(ReadOnlySpan series)

let private newRows () =
    frame
        [|
            ReadOnlySeries.Create([| 1.0 / 3.0; -0.0; nan; 1e300 |], name = "x")
            ReadOnlySeries.Create([| "unused"; "b"; "a"; "c" |], name = "k")
            ReadOnlySeries.Create([| 7L; 2L; -1L; 2L |], name = "n")
        |]

let private bits (design: DesignMatrix) =
    [|
        yield! BitConverter.GetBytes design.RowCount
        for row in 0 .. design.RowCount - 1 do
            for value in design.RowSpan(row).ToArray() do
                yield! BitConverter.GetBytes value
    |]

let private modelBits (model: ModelSchema) =
    let block = Assert.Single model.Varying

    let schools = Assert.IsType<GroupIndex<string>>(block.Groups).Map(ReadOnlySpan [| "S3"; "S1"; "S2"; "S3" |])

    [|
        yield! bits ((nonNull model.Population).Transform(newRows ()))
        yield! bits (block.Design.Transform(newRows ()))
        for code in schools.Codes.ToArray() do
            yield! BitConverter.GetBytes code
    |]

let private saveAll folder =
    let save name (schema: DesignSchema) =
        File.WriteAllBytes(Path.Combine(folder, name + ".bits"), bits (schema.Transform(newRows ())))
        use file = File.Create(Path.Combine(folder, name + ".schema"))
        schema.Save file

    let x = [| 0.1; 0.2; 0.7 |]
    let levels = [| "c"; "unused"; "b"; "a" |]

    let k =
        Series.Create(
            [| "c"; "A"; "b" |],
            name = "k",
            categories = CategorySet.Create(HashSet<string>(levels, StringComparer.OrdinalIgnoreCase))
        )

    DesignMatrixBuilder()
        .Intercept()
        .Continuous("x", ReadOnlySpan x, Center.Mean, Scale.SampleStandardDeviation)
        .Categorical(k, Coding.Treatment "b", levels)
        .Categorical("n", ReadOnlySpan [| 2L; -1L; 2L |], ReadOnlySpan [| 2L; 7L; -1L |], Coding.Sum())
        .Interaction("x", "k")
        .Build()
        .Schema
    |> save "coded"

    DesignMatrixBuilder()
        .Categorical("k", ReadOnlySpan [| "a"; "b"; "c" |], ReadOnlySpan levels, Coding.Indicators())
        .Continuous("x", ReadOnlySpan x, Center.Mean)
        .Build()
        .Schema
    |> save "indicators"

    let line = DesignMatrixBuilder().Intercept().Continuous("x", ReadOnlySpan x, Center.Mean).Build()

    let schools = GroupIndex.Create(Series.Create([| "S1"; "S2"; "S1" |], name = "school"), [| "S2"; "S1"; "S3" |])

    let spec =
        RegressionSpec(line, Response.Gaussian(ReadOnlySpan [| 1.0; 2.0; 3.0 |]), Link.Identity)
            .WithVarying(schools, line, Covariance.Diagonal)

    let model = ModelSchema.From spec
    File.WriteAllBytes(Path.Combine(folder, "varying.bits"), modelBits model)
    use file = File.Create(Path.Combine(folder, "varying.schema"))
    SchemaFormat.Save(file, model, SavedFileLimits.Default)

[<Fact>]
let Save () =
    inFolder (fun folder ->
        saveAll folder
        Assert.Equal(6, Directory.GetFiles(folder).Length))

[<Fact>]
let Load () =
    inFolder (fun folder ->
        if (sharedFolder ()).IsNone then saveAll folder

        for name in [ "coded"; "indicators" ] do
            use file = File.OpenRead(Path.Combine(folder, name + ".schema"))
            let schema = DesignSchema.Load file
            Assert.Equal<byte>(
                File.ReadAllBytes(Path.Combine(folder, name + ".bits")),
                bits (schema.Transform(newRows ()))
            )

            let unknown =
                frame
                    [|
                        ReadOnlySeries.Create([| 1.0 |], name = "x")
                        ReadOnlySeries.Create([| "d" |], name = "k")
                        ReadOnlySeries.Create([| 2L |], name = "n")
                    |]

            Assert.Throws<ArgumentException>(fun () -> schema.Transform unknown |> ignore) |> ignore

        use file = File.OpenRead(Path.Combine(folder, "varying.schema"))
        let model = SchemaFormat.Load(file, SavedFileLimits.Default)
        Assert.Equal<byte>(File.ReadAllBytes(Path.Combine(folder, "varying.bits")), modelBits model))

/// Runs one test above, or its C# twin, in a new process.
let private run (project: string) (test: string) (folder: string) =
    task {
        // Both projects have the same layout below their own folders.
        let assembly =
            Path.Combine(
                AppContext.BaseDirectory.Replace("Axiotypic.Modeling.FSharp.Tests", project, StringComparison.Ordinal),
                project + ".dll"
            )

        let start =
            ProcessStartInfo(
                "dotnet",
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            )

        start.Environment[FolderVariable] <- folder
        start.ArgumentList.Add assembly
        start.ArgumentList.Add "--filter-method"
        start.ArgumentList.Add $"*.SchemaExchangeTests.{test}"
        use child = nonNull (Process.Start start)
        let errors = child.StandardError.ReadToEndAsync()
        let! output = child.StandardOutput.ReadToEndAsync()
        let! errors = errors
        do! child.WaitForExitAsync()
        // The code is not 0 if the filter finds no test.
        Assert.True((child.ExitCode = 0), $"{project} {test}:\n{output}\n{errors}")
    }

[<Theory>]
[<Trait("Tier", "Functional")>]
[<InlineData("Axiotypic.Modeling.Tests", "Axiotypic.Modeling.FSharp.Tests")>]
[<InlineData("Axiotypic.Modeling.FSharp.Tests", "Axiotypic.Modeling.Tests")>]
let ``a schema saved in one language loads in a new process of the other`` (writer: string) (reader: string) =
    task {
        let folder = Directory.CreateTempSubdirectory "axiotypic-schema-"

        try
            do! run writer "Save" folder.FullName
            do! run reader "Load" folder.FullName
        finally
            folder.Delete true
    }
