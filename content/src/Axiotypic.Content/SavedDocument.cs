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
    /// Does the same as <see cref="Save"/> with a function that returns a task. Nothing ends the document or takes its place before
    /// the task has completed.
    /// </summary>
    /// <typeparam name="TWriter">The writer for the format.</typeparam>
    /// <param name="path">The path that the caller chose.</param>
    /// <param name="write">Writes the document. The caller supplies it, and it can throw anything.</param>
    /// <param name="start">Makes the writer for the output. Files that the document needs wait with it.</param>
    /// <param name="cancellationToken">Goes to <paramref name="write"/>. If it is canceled, no file takes its place.</param>
    public static Task SaveAsync<TWriter>(
        string path,
        Func<TWriter, CancellationToken, Task> write,
        Func<TextWriter, PendingFiles, TWriter> start,
        CancellationToken cancellationToken)
        where TWriter : ContentWriter
    {
        // An argument that is wrong fails at the call, and not in a task that the caller may not await. The full path also keeps
        // its meaning if the program changes its directory while the function waits.
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentNullException.ThrowIfNull(write);
        return SaveToAsync(Path.GetFullPath(path), write, start, cancellationToken);
    }

    private static async Task SaveToAsync<TWriter>(
        string path,
        Func<TWriter, CancellationToken, Task> write,
        Func<TextWriter, PendingFiles, TWriter> start,
        CancellationToken cancellationToken)
        where TWriter : ContentWriter
    {
        cancellationToken.ThrowIfCancellationRequested();
        var (place, mode) = Find(path);

        // As in Save, only this ends after an error or a cancellation.
        using var files = new PendingFiles();
        var output = new StreamWriter(files.Create(place, mode)) { NewLine = "\n" };
        var writer = start(output, files);
        await write(writer, cancellationToken).ConfigureAwait(false);

        // The function can return early when the token is canceled, without an error. The document is then not complete, and an
        // error at its end must not hide the cancellation.
        cancellationToken.ThrowIfCancellationRequested();
        writer.Dispose();
        await output.DisposeAsync().ConfigureAwait(false);

        // The end of a large document can take long. After this, a cancellation has no effect.
        cancellationToken.ThrowIfCancellationRequested();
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
