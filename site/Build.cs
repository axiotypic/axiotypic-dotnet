#!/usr/bin/env -S dotnet --
#:include ApiReference.cs
#:include Bibliography.cs
#:include MethodPages.cs
#:include QuartoRelease.cs
#:property IsPackable=false
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

// Builds the documentation site into artifacts/site. It compiles the libraries, writes the API reference with docfx and
// the other pages with Quarto, and fails on any warning. It needs git and the SDK that global.json names. It downloads
// Quarto the first time.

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
var links = Path.Combine(site, "obj", "links");
var book = Path.Combine(site, "obj", "book");
var output = Path.Combine(repository, "artifacts", "site");

try
{
    foreach (var directory in new[] { assemblies, pages, links, book, output })
    {
        if (Directory.Exists(directory))
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    Directory.CreateDirectory(assemblies);
    Directory.CreateDirectory(links);

    var quarto = QuartoRelease.Install(Path.Combine(repository, "artifacts", "tools"));
    string[] cited = ["*.cs", "*.fs", "*.fsi", "*.fsx", "*.md", "*.qmd", "*.py", "*.R"];
    var sources = Run("git", ["ls-files", "--cached", "--others", "--exclude-standard", "--", .. cited, ":!eng"], show: false)
        .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
        .Where(path => File.Exists(Path.Combine(repository, path)))
        .Select(path => KeyValuePair.Create(path, File.ReadAllText(Path.Combine(repository, path))));
    var entries = Run(quarto, ["pandoc", Path.Combine(site, "references.bib"), "--to", "csljson"], show: false);
    Check("bibliography", Bibliography.FindProblems(entries, sources));
    var methods = MethodPages.Read(Run(quarto, ["inspect", site], show: false));

    Run("dotnet", ["tool", "restore"]);
    foreach (var project in projects)
    {
        Run("dotnet", ["build", project, "--configuration", "Release"]);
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
        Check($"comments in {library}", ApiReference.FindRepeatedParameters($"{path}.xml"));
    }

    var configuration = Path.Combine(site, "api", "docfx.json");
    Check("docfx metadata", ApiReference.FindProblems(Run("dotnet", ["docfx", "metadata", configuration])));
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

    File.WriteAllText(Path.Combine(links, "methods.md"), MethodPages.WriteOverwrites(methods));
    Check("docfx build", ApiReference.FindProblems(Run("dotnet", ["docfx", "build", configuration])));

    var apis = MethodPages.ReadLinks(File.ReadAllText(Path.Combine(output, "api", "xrefmap.yml")));
    Check("method pages", MethodPages.FindUnknownApis(methods, apis));
    File.WriteAllText(Path.Combine(site, "obj", "apis.json"), apis.ToJsonString());
    Check("quarto render", MethodPages.FindProblems(Run(quarto, ["render", site])));
    foreach (var file in Directory.EnumerateFiles(book, "*", SearchOption.AllDirectories))
    {
        var target = Path.Combine(output, Path.GetRelativePath(book, file));
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        File.Copy(file, target);
    }

    Check("links", MethodPages.FindBrokenLinks(output));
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

// Runs a program from the root of the repository and returns its output. Only some of the output is worth showing.
string Run(string program, string[] arguments, bool show = true)
{
    var text = new StringBuilder();
    using var process = new Process
    {
        StartInfo = new(program, arguments)
        {
            WorkingDirectory = repository,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            Environment = { ["NO_COLOR"] = "1" },
        },
    };
    process.OutputDataReceived += Receive;
    process.ErrorDataReceived += ReceiveError;
    process.Start();
    process.BeginOutputReadLine();
    process.BeginErrorReadLine();
    process.WaitForExit();
    return process.ExitCode == 0
        ? text.ToString()
        : throw new InvalidDataException($"{program} {string.Join(' ', arguments)} exited with code {process.ExitCode}.");

    void Receive(object sender, DataReceivedEventArgs line) => Add(line.Data, show);

    // The error stream stays out of the text of a program whose output is data.
    void ReceiveError(object sender, DataReceivedEventArgs line)
    {
        if (show)
        {
            Add(line.Data, visible: true);
        }
        else if (line.Data is not null)
        {
            Console.Error.WriteLine(line.Data);
        }
    }

    void Add(string? line, bool visible)
    {
        if (line is not null)
        {
            lock (text)
            {
                text.AppendLine(line);
                if (visible)
                {
                    Console.WriteLine(line);
                }
            }
        }
    }
}
