// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Content;

/// <summary>
/// New files that take their places together, once all of them are complete. Until then each is beside its place under another
/// name, so no reader finds half a file. <see cref="Dispose"/> removes those that never took their places.
/// </summary>
internal sealed class PendingFiles : IDisposable
{
    // In the order of the calls to Create.
    private readonly List<(FileStream Content, string Path)> _files = [];

    /// <summary>Starts a new file. The caller writes its content and closes it.</summary>
    /// <param name="path">The full path of the place that the file takes later.</param>
    /// <param name="mode">Who can use the file, or <see langword="null"/> for the default of the system.</param>
    public FileStream Create(string path, UnixFileMode? mode = null)
    {
        var options = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write };
        if (mode is { } start && !OperatingSystem.IsWindows())
        {
            options.UnixCreateMode = start;
        }

        var content = new FileStream(Path.Combine(Path.GetDirectoryName(path) ?? "", $"{Path.GetRandomFileName()}.tmp"), options);
        _files.Add((content, path));
        if (mode is { } exact && !OperatingSystem.IsWindows() && File.GetUnixFileMode(content.SafeFileHandle) != exact)
        {
            // The system took away the permissions that its mask denies to a new file. The old file had them.
            File.SetUnixFileMode(content.SafeFileHandle, exact);
        }

        return content;
    }

    /// <summary>Saves a whole file. After an error, nothing of it stays.</summary>
    /// <param name="path">The full path of the place that the file takes later.</param>
    /// <param name="content">The content.</param>
    public void Add(string path, ReadOnlySpan<byte> content)
    {
        var file = Create(path);
        try
        {
            using (file)
            {
                file.Write(content);
            }
        }
        catch
        {
            _files.RemoveAt(_files.Count - 1);
            Remove(file);
            throw;
        }
    }

    /// <summary>
    /// Puts each file in its place, over any old one. The first goes last, so that a document never links to an image that is not
    /// there yet.
    /// </summary>
    public void Keep()
    {
        for (; _files.Count > 0; _files.RemoveAt(_files.Count - 1))
        {
            var (content, path) = _files[^1];
            File.Move(content.Name, path, overwrite: true);
        }
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        foreach (var (content, _) in _files)
        {
            Remove(content);
        }

        _files.Clear();
    }

    /// <summary>Removes part of a file after another error, which is the one that the caller must see.</summary>
    private static void Remove(FileStream file)
    {
        try
        {
            // Closing the file writes what it still holds, so a full disk can fail here too.
            file.Dispose();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
        }

        try
        {
            File.Delete(file.Name);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
        }
    }
}
