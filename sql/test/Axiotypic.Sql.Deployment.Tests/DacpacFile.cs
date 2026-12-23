// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.IO.Compression;

namespace Axiotypic.Sql.Deployment.Tests;

/// <summary>DACPACs written part by part, for what a build would not produce.</summary>
internal static class DacpacFile
{
    private const string Namespace = "http://schemas.microsoft.com/sqlserver/dac/Serialization/2012/02";

    /// <summary>Writes a DACPAC with these model elements and parts.</summary>
    public static async Task<string> WriteAsync(string directory, string elements = "", params (string Entry, string Text)[] parts)
    {
        var path = Path.Combine(directory, "shop.dacpac");
        await using var archive = await ZipFile.OpenAsync(path, ZipArchiveMode.Create, TestContext.Current.CancellationToken);
        await AddAsync(archive, "DacMetadata.xml", $"<DacType xmlns=\"{Namespace}\"><Name>shop</Name><Version>1.0.0.0</Version></DacType>");
        await AddAsync(archive, "model.xml", $"<DataSchemaModel xmlns=\"{Namespace}\"><Header /><Model>{elements}</Model></DataSchemaModel>");
        foreach (var (entry, text) in parts)
        {
            await AddAsync(archive, entry, text);
        }

        return path;
    }

    /// <summary>Copies a DACPAC with one part replaced.</summary>
    public static async Task<string> CopyWithAsync(string source, string directory, string entry, string text)
    {
        var path = Path.Combine(directory, Path.GetFileName(source));
        File.Copy(source, path);
        await using var archive = await ZipFile.OpenAsync(path, ZipArchiveMode.Update, TestContext.Current.CancellationToken);
        archive.GetEntry(entry)?.Delete();
        await AddAsync(archive, entry, text);
        return path;
    }

    private static async Task AddAsync(ZipArchive archive, string entry, string text)
    {
        await using var writer = new StreamWriter(await archive.CreateEntry(entry).OpenAsync(TestContext.Current.CancellationToken));
        await writer.WriteAsync(text.AsMemory(), TestContext.Current.CancellationToken);
    }
}

/// <summary>A directory that one test creates and deletes.</summary>
internal sealed class TestDirectory : IDisposable
{
    private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory("axiotypic-sql-test-");

    public string FullName => _directory.FullName;

    public async Task<string> WriteAsync(string path, string text)
    {
        var full = Path.Combine(FullName, path);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        await File.WriteAllTextAsync(full, text, TestContext.Current.CancellationToken);
        return full;
    }

    public void Dispose() => _directory.Delete(recursive: true);
}
