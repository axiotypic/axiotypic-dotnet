#!/usr/bin/env -S dotnet --
#:include ApiReference.cs
#:property IsPackable=false
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

// Builds the documentation site into artifacts/site. It compiles the libraries, writes the API reference with docfx, and
// fails on any warning. It needs the SDK that global.json names.

using System.Diagnostics;
using System.Text;
using Axiotypic.Engineering;

// docfx finds the packages of an assembly through its .deps.json file, and only the assembly's own project writes one.
string[] projects =
[
    "numerics/src/Axiotypic.Numerics",
    "numerics/src/Axiotypic.Numerics.FSharp",
    "bayesian/src/Axiotypic.Bayesian",
];
string[] fsharpLibraries = ["Axiotypic.Numerics.FSharp"];

// Comments on public converters name these internal types, which have no page.
string[] internalTypes =
[
    "Axiotypic.Numerics.Serialization.SeriesJsonReader",
    "Axiotypic.Numerics.Serialization.SeriesJsonWriter",
    "Axiotypic.Numerics.Serialization.ValueLabelCollectionJsonWriter",
];

// CI maps [CallerFilePath] to /_/, so ask the SDK where this file is.
var site = (string)AppContext.GetData("EntryPointFileDirectoryPath")!;
var repository = Path.GetFullPath(Path.Combine(site, ".."));
var assemblies = Path.Combine(site, "obj", "assemblies");
var pages = Path.Combine(site, "obj", "api");
var output = Path.Combine(repository, "artifacts", "site");

try
{
    foreach (var directory in new[] { assemblies, pages, output })
    {
        if (Directory.Exists(directory))
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    Directory.CreateDirectory(assemblies);
    Run("tool", "restore");
    foreach (var project in projects)
    {
        Run("build", project, "--configuration", "Release");
        var binaries = Path.Combine(repository, project, "bin", "Release", "net11.0");
        foreach (var file in Directory.EnumerateFiles(binaries))
        {
            File.Copy(file, Path.Combine(assemblies, Path.GetFileName(file)), overwrite: true);
        }
    }

    foreach (var library in fsharpLibraries)
    {
        var path = Path.Combine(assemblies, library);
        ApiReference.CorrectMeasureIds($"{path}.dll", $"{path}.xml");
    }

    var configuration = Path.Combine(site, "api", "docfx.json");
    Check("docfx metadata", ApiReference.FindProblems(Run("docfx", "metadata", configuration)));
    var written = Directory.GetFiles(pages, "*.yml").Select(File.ReadAllText).ToList();
    foreach (var library in fsharpLibraries)
    {
        Check(
            $"docfx left out the documentation, or the summary, of these members of {library}",
            ApiReference.FindLostMembers(Path.Combine(assemblies, $"{library}.xml"), written));
    }

    var documented = projects.Select(static project => Path.GetFileName(project)).ToHashSet(StringComparer.Ordinal);
    var otherLibraries = Directory.GetFiles(assemblies, "Axiotypic.*.xml")
        .Where(path => !documented.Contains(Path.GetFileNameWithoutExtension(path)));
    Check(
        "comments refer to names that do not exist",
        ApiReference.FindUnknownReferences(written, otherLibraries, internalTypes));

    Check("docfx build", ApiReference.FindProblems(Run("docfx", "build", configuration)));
}
catch (InvalidDataException exception)
{
    Console.Error.WriteLine($"error: {exception.Message}");
    return 1;
}

var files = new DirectoryInfo(output).GetFiles("*", SearchOption.AllDirectories);
Console.WriteLine($"Wrote {files.Length} files, {files.Sum(static file => file.Length) / 1e6:F1} MB, to artifacts/site.");
return 0;

static void Check(string source, IReadOnlyList<string> problems)
{
    if (problems.Count > 0)
    {
        throw new InvalidDataException($"{source}:{Environment.NewLine}{string.Join(Environment.NewLine, problems)}");
    }
}

// Runs the dotnet command from the root of the repository, shows its output and returns it.
string Run(params string[] arguments)
{
    var text = new StringBuilder();
    using var process = new Process
    {
        StartInfo = new("dotnet", arguments)
        {
            WorkingDirectory = repository,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        },
    };
    process.OutputDataReceived += Receive;
    process.ErrorDataReceived += Receive;
    process.Start();
    process.BeginOutputReadLine();
    process.BeginErrorReadLine();
    process.WaitForExit();
    return process.ExitCode == 0
        ? text.ToString()
        : throw new InvalidDataException($"dotnet {string.Join(' ', arguments)} exited with code {process.ExitCode}.");

    void Receive(object sender, DataReceivedEventArgs line)
    {
        if (line.Data is not null)
        {
            lock (text)
            {
                Console.WriteLine(line.Data);
                text.AppendLine(line.Data);
            }
        }
    }
}
