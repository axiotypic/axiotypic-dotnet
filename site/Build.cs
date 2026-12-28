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

using System.ComponentModel;
using System.Diagnostics;
using System.Text;
using Axiotypic.Engineering;

// docfx finds the packages of an assembly through its .deps.json file, and only the assembly's own project writes one.
string[] projects =
[
    "numerics/src/Axiotypic.Numerics",
    "numerics/src/Axiotypic.DataFrames",
    "numerics/src/Axiotypic.DataFrames.FSharp",
    "numerics/src/Axiotypic.Statistics",
    "numerics/src/Axiotypic.Statistics.FSharp",
    "numerics/src/Axiotypic.Statistics.Regression",
    "bayesian/src/Axiotypic.Statistics.Bayesian",
];
string[] fsharpLibraries = ["Axiotypic.DataFrames.FSharp", "Axiotypic.Statistics.FSharp"];

// Comments on public converters name these internal types, which have no page.
string[] internalTypes =
[
    "Axiotypic.DataFrames.Serialization.SeriesJsonReader",
    "Axiotypic.DataFrames.Serialization.SeriesJsonWriter",
    "Axiotypic.DataFrames.Serialization.ValueLabelCollectionJsonWriter",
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
    var sources = Run(
        "git",
        ["-c", "core.quotePath=false", "ls-files", "--cached", "--others", "--exclude-standard", "--", .. cited, ":!eng"],
        show: false)
        .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
        .Where(path => File.Exists(Path.Combine(repository, path)))
        .Select(path => KeyValuePair.Create(path, File.ReadAllText(Path.Combine(repository, path))))
        .ToList();
    var entries = Run(quarto, ["pandoc", Path.Combine(site, "references.bib"), "--to", "csljson"], show: false);
    Check("bibliography", Bibliography.FindProblems(entries, sources));
    var inspection = Run(quarto, ["inspect", site], show: false);
    var methods = MethodPages.Read(inspection);
    Check("sources of the pages", MethodPages.FindSourceProblems(inspection, [.. sources
        .Where(static source => source.Key.StartsWith("site/", StringComparison.Ordinal)
            && source.Key.EndsWith(".qmd", StringComparison.Ordinal))
        .Select(static source => KeyValuePair.Create(source.Key["site/".Length..], source.Value))]));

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

    foreach (var library in projects.Select(static project => Path.GetFileName(project)))
    {
        Check($"comments in {library}", ApiReference.FindInheritedFirst(Path.Combine(assemblies, $"{library}.xml")));
    }

    var configuration = Path.Combine(site, "api", "docfx.json");
    Check("docfx metadata", ApiReference.FindProblems(Run("dotnet", ["docfx", "metadata", configuration])));
    foreach (var page in Directory.GetFiles(pages, "*.yml"))
    {
        File.WriteAllText(page, ApiReference.RemoveGeneratedSources(File.ReadAllText(page)));
    }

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
    Check("links back to method pages", MethodPages.FindMissingLinksBack(methods, apis, output));
    File.WriteAllText(Path.Combine(site, "obj", "apis.json"), MethodPages.SelectLinks(methods, apis).ToJsonString());
    Check("quarto render", MethodPages.FindProblems(Run(quarto, ["render", site])));
    foreach (var file in Directory.EnumerateFiles(book, "*", SearchOption.AllDirectories))
    {
        var target = Path.Combine(output, Path.GetRelativePath(book, file));
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        File.Copy(file, target);
    }

    Check("links", MethodPages.FindBrokenLinks(output));

    // The site shows work that no release has yet. GitHub Pages cannot send a header that says so to search engines.
    Check("search engines", MethodPages.HideFromSearch(output));
}
catch (Exception exception) when (exception
    is InvalidDataException or IOException or UnauthorizedAccessException or HttpRequestException
        or TaskCanceledException or Win32Exception)
{
    // These include a file in use, a failed or slow download, and a program that is not installed.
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
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
            Environment = { ["NO_COLOR"] = "1" },
        },
    };

    // Settings of the caller could hide the warnings of Quarto, replace its parts, or move the output of the libraries.
    var environment = process.StartInfo.Environment;
    foreach (var name in environment.Keys
        .Where(static name => name.StartsWith("QUARTO_", StringComparison.OrdinalIgnoreCase)
            || name.Equals("Platform", StringComparison.OrdinalIgnoreCase))
        .ToList())
    {
        environment.Remove(name);
    }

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
