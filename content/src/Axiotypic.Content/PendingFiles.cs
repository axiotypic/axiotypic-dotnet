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

        var content = new FileStream(TemporaryName(path), options);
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
    /// there yet. If one cannot take its place, the old files come back and the new ones go away. Nothing else may write to the same
    /// places meanwhile, because this would undo that too.
    /// </summary>
    public void Keep()
    {
        // The places that have changed. Each old file has another name until all of the new ones are in place.
        var changed = new List<(string Path, string? Old)>();
        try
        {
            for (; _files.Count > 0; _files.RemoveAt(_files.Count - 1))
            {
                var (content, path) = _files[^1];

                // Nothing can fail after the last file takes its place, so nothing has to bring back the file that it replaces.
                var isLast = _files.Count is 1;
                var old = isLast ? null : SetAside(path);
                if (old is not null)
                {
                    changed.Add((path, old));
                }

                // Replace only what can come back. A link to a directory is not a file, so it has no second name and must stay.
                File.Move(content.Name, path, overwrite: isLast || old is not null);
                if (old is null)
                {
                    changed.Add((path, null));
                }
            }
        }
        catch
        {
            for (var index = changed.Count - 1; index >= 0; index--)
            {
                Restore(changed[index].Path, changed[index].Old);
            }

            throw;
        }

        foreach (var (_, old) in changed)
        {
            if (old is not null)
            {
                Delete(old);
            }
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

    /// <summary>A new name in the directory of a file, so that a move between the two never copies the content.</summary>
    private static string TemporaryName(string path) => Path.Combine(Path.GetDirectoryName(path) ?? "", $"{Path.GetRandomFileName()}.tmp");

    /// <summary>Gives an old file a second name, from which <see cref="Restore"/> can bring it back.</summary>
    /// <returns>The second name, or <see langword="null"/> if there is no old file.</returns>
    private static string? SetAside(string path)
    {
        var file = new FileInfo(path);
        if (!file.Exists)
        {
            return null;
        }

        if (OperatingSystem.IsWindows() && file.IsReadOnly)
        {
            // Windows does not replace such a file. It would not delete the second name either, so do not make one.
            throw new UnauthorizedAccessException($"The file '{path}' is read-only, so a new one cannot take its place.");
        }

        var old = TemporaryName(path);

        // With a hard link, the old file also keeps its place until the new one takes it. Windows gets none, because while another
        // program has the file open, Windows can refuse to delete the second name. A move then fails at once and changes nothing.
        // Systems differ in whether a hard link to a symbolic link leads to the link or to its target, so move such a link too.
        if (!OperatingSystem.IsWindows() && file.LinkTarget is null)
        {
            try
            {
                _ = File.CreateHardLink(old, path);
                return old;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or PlatformNotSupportedException)
            {
                // Some file systems have no hard links, and some systems refuse one to a file of another user.
            }
        }

        File.Move(path, old);
        return old;
    }

    /// <summary>Brings back an old file, or removes a new one that replaced nothing, after an error that the caller must see.</summary>
    private static void Restore(string path, string? old)
    {
        if (old is null)
        {
            Delete(path);
            return;
        }

        try
        {
            File.Move(old, path, overwrite: true);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // The old file stays under its second name, because no other copy of it may be left.
            return;
        }

        // If the new file never took the place, both names lead to one file. Linux and macOS then keep both after the move.
        Delete(old);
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

        Delete(file.Name);
    }

    /// <summary>Deletes a file if the system allows it. If it does not, the file stays.</summary>
    private static void Delete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
        }
    }
}
