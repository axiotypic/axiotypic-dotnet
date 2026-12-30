// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Content;

/// <summary>Saves a document that is complete, or none at all.</summary>
internal static class SavedDocument
{
    /// <summary>Writes a new file, which takes the place of the old one only after the whole document is in it.</summary>
    /// <typeparam name="TWriter">The writer for the format.</typeparam>
    /// <param name="path">The path that the caller chose.</param>
    /// <param name="write">Writes the document. The caller supplies it, and it can throw anything.</param>
    /// <param name="start">Makes the writer for the output. Files that the document needs wait with it.</param>
    public static void Save<TWriter>(string path, Action<TWriter> write, Func<TextWriter, PendingFiles, TWriter> start)
        where TWriter : ContentWriter
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentNullException.ThrowIfNull(write);
        var (place, mode) = Find(Path.GetFullPath(path));

        // After an error, only this ends. To end the document too could throw again and hide the first error.
        using var files = new PendingFiles();
        var output = new StreamWriter(files.Create(place, mode)) { NewLine = "\n" };
        var writer = start(output, files);
        write(writer);
        writer.Dispose();
        output.Dispose();
        files.Keep();
    }

    /// <summary>
    /// Finds the file to replace and who can use it. It fails now, and not after the work, if the directory does not exist or the
    /// old file cannot be written.
    /// </summary>
    private static (string Place, UnixFileMode? Mode) Find(string path)
    {
        // Replace the file that a link leads to and not the link itself, as a StreamWriter does.
        var file = new FileInfo(path);
        var place = file.LinkTarget is null ? path : file.ResolveLinkTarget(returnFinalTarget: true)!.FullName;
        try
        {
            using var old = File.OpenHandle(place, FileMode.Open, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
            return (place, OperatingSystem.IsWindows() ? null : File.GetUnixFileMode(old));
        }
        catch (FileNotFoundException)
        {
            return (place, null);
        }
    }
}
