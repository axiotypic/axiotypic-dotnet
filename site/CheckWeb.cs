#!/usr/bin/env -S dotnet --
#:include CheckReport.cs
#:include DoiRecords.cs
#:include ExternalLinks.cs
#:include PoliteClient.cs
#:include QuartoRelease.cs
#:property IsPackable=false
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

// Checks the links from the site's sources to other sites, and compares each work in the bibliography that has a DOI
// with the public record of that DOI. It fails when a link or a detail is certainly wrong. It needs git and the
// network, and it downloads Quarto the first time.

using System.ComponentModel;
using System.Diagnostics;
using Axiotypic.Engineering;

// Records contain mistakes. If the record is wrong and the entry is right, copy the line of the failure here from the
// report, in a raw string. It fails again when the entry or the record changes.
HashSet<string> accepted =
[
    // The record has the year of a later electronic edition.
    """
    cohen1988 (https://doi.org/10.4324/9780203771587): year: "1988", but Crossref has "2013"
    """,
    """
    silverman1986 (https://doi.org/10.1201/9781315140919): year: "1986", but Crossref has "2018"
    """,

    // The record misspells the name.
    """
    grieve1873 (https://doi.org/10.1097/00000441-187301000-00038): authors: "Robert Grieve", but Crossref has "EOBERT GRIEVE"
    """,

    // The record names only the first of the three authors.
    """
    liu1998 (https://doi.org/10.1093/biomet/85.4.755): authors: "Chuanhai Liu / Donald B. Rubin / Ying Nian Wu", but Crossref has "C Liu"
    """,
];

var site = (string)AppContext.GetData("EntryPointFileDirectoryPath")!;
var repository = Path.GetFullPath(Path.Combine(site, ".."));
try
{
    var quarto = QuartoRelease.Install(Path.Combine(repository, "artifacts", "tools"));
    var works = Run(quarto, "pandoc", Path.Combine(site, "references.bib"), "--to", "csljson");
    var sources = Run(
        "git", "-c", "core.quotePath=false", "ls-files", "--", "*.qmd", "*.md", "*.yml", "*.json", "*.tmpl")
        .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
        .Select(path => KeyValuePair.Create(path, File.ReadAllText(Path.Combine(site, path))));

    // Name no project and no person in a request.
    using var http = new HttpClient { DefaultRequestHeaders = { { "User-Agent", "link-checker/1.0" } } };
    var client = new PoliteClient(http, Task.Delay);
    var checks = new (string Subject, Task<Finding[]> Findings)[]
    {
        ("External links", Task.WhenAll(ExternalLinks.Find(sources, works)
            .Select(link => ExternalLinks.CheckAsync(link.Key, link.Value, client, Exists)))),
        ("Works with a DOI", DoiRecords.CheckAsync(works, client)),
    };

    var hasFailed = false;
    foreach (var (subject, findings) in checks)
    {
        var report = CheckReport.Write(subject, await findings.ConfigureAwait(false), accepted);
        hasFailed |= report.HasFailed;
        await Console.Out.WriteLineAsync(report.Text).ConfigureAwait(false);
        if (Environment.GetEnvironmentVariable("GITHUB_STEP_SUMMARY") is { Length: > 0 } summary)
        {
            // Text from other servers must not become markup.
            await File.AppendAllTextAsync(summary, $"````text\n{report.Text}````\n\n").ConfigureAwait(false);
        }
    }

    return hasFailed ? 1 : 0;
}
catch (Exception exception) when (exception
    is InvalidDataException or IOException or HttpRequestException or TaskCanceledException or Win32Exception)
{
    // These include a failed or slow download of Quarto, and a program that is not installed.
    await Console.Error.WriteLineAsync($"error: {exception.Message}").ConfigureAwait(false);
    return 1;
}

bool Exists(string path) => Path.Exists(Path.Combine(repository, path));

string Run(string program, params string[] arguments)
{
    var result = Process.RunAndCaptureText(new ProcessStartInfo(program, arguments)
    {
        WorkingDirectory = site,
        RedirectStandardOutput = true,
        RedirectStandardError = true,
    });
    return result.ExitStatus.ExitCode == 0
        ? result.StandardOutput
        : throw new InvalidDataException(
            $"{program} exited with code {result.ExitStatus.ExitCode}. {result.StandardError}");
}
