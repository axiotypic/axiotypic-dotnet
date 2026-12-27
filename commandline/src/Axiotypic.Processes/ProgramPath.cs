// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.InteropServices;

namespace Axiotypic.Processes;

/// <summary>
/// Finds a program in PATH alone. The operating system and .NET also look in the current directory and in this program's
/// own, so a file in a checkout could otherwise run in place of the program that was meant.
/// </summary>
internal static partial class ProgramPath
{
    // X_OK, which asks whether the current user can run a file.
    private const int CanRun = 1;

    // Tried in this order in each directory. A shell tries .com first, but Windows itself adds only .exe.
    private static readonly string[] s_windowsExtensions = [".exe", ".com"];
    private static readonly string[] s_batchExtensions = [".bat", ".cmd"];

    /// <summary>Throws unless <paramref name="program"/> is a name or a full path.</summary>
    public static void Check(string program, string parameterName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(program, parameterName);
        if (program.Contains('\0', StringComparison.Ordinal))
        {
            throw new ArgumentException("The program has a null character.", parameterName);
        }

        if (!IsName(program) && !Path.IsPathFullyQualified(program))
        {
            throw new ArgumentException($"'{program}' is a relative path. Give a full path, or a name to look for in PATH.", parameterName);
        }
    }

    /// <summary>The full path of the program, or <see langword="null"/>.</summary>
    /// <exception cref="ProcessStartException">Only a file that Windows cannot start without a shell is there.</exception>
    public static string? Find(string program, string? path)
    {
        if (!IsName(program))
        {
            return !File.Exists(program) ? null
                : !OperatingSystem.IsWindows() || HasExtension(program, s_windowsExtensions) ? program
                : throw Refuse(program, program);
        }

        var directories = Directories(path ?? "");
        if (!OperatingSystem.IsWindows())
        {
            return FirstFile(directories, [program], IsExecutable);
        }

        // A name that holds a dot may still lack its extension, as my.tool does for my.tool.exe.
        var found = FirstFile(directories, WithExtension(program, s_windowsExtensions), File.Exists);
        return found is null && FirstFile(directories, WithExtension(program, s_batchExtensions), File.Exists) is { } batch
            ? throw Refuse(program, batch)
            : found;
    }

    private static bool IsName(string program) => Path.GetFileName(program) == program && program is not ("." or "..");

    private static IEnumerable<string> Directories(string path)
    {
        var start = 0;
        while (start < path.Length)
        {
            // Only an opening quote at the start of a Windows entry protects separators.
            var searchFrom = start;
            if (OperatingSystem.IsWindows() && path.AsSpan(start).TrimStart() is ['"', .. var quoted])
            {
                var end = quoted.IndexOf('"');
                if (end < 0)
                {
                    yield break;
                }

                searchFrom = path.Length - quoted.Length + end + 1;
            }

            var separator = path.IndexOf(Path.PathSeparator, searchFrom, StringComparison.Ordinal);
            if (separator < 0)
            {
                separator = path.Length;
            }

            var directory = path.AsSpan(start, separator - start);
            start = separator + 1;
            if (OperatingSystem.IsWindows())
            {
                directory = directory.Trim();
                if (directory is ['"', .. var inside, '"'])
                {
                    directory = inside;
                }

                if (directory.Contains('"'))
                {
                    continue;
                }
            }

            if (Path.IsPathFullyQualified(directory))
            {
                yield return directory.ToString();
            }
        }
    }

    private static string? FirstFile(IEnumerable<string> directories, string[] names, Func<string, bool> isProgram)
    {
        foreach (var directory in directories)
        {
            foreach (var name in names)
            {
                var file = Path.Combine(directory, name);
                if (isProgram(file))
                {
                    return file;
                }
            }
        }

        return null;
    }

    private static string[] WithExtension(string name, string[] extensions) =>
        HasExtension(name, extensions) ? [name] : [.. extensions.Select(extension => name + extension)];

    private static bool HasExtension(string path, string[] extensions) => extensions.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase);

    // A shell also goes on to the next directory when the file is one that only another user can run.
    private static bool IsExecutable(string path) => File.Exists(path) && Access(path, CanRun) is 0;

    private static ProcessStartException Refuse(string program, string file) => new(program, HasExtension(file, s_batchExtensions)
        ? $"'{program}' was not started, because {file} is a batch file. cmd.exe would run it and parse the arguments again, so part of an argument could run as a command."
        : $"'{program}' was not started. Windows starts only .exe and .com files without a shell.");

    [LibraryImport("libc", EntryPoint = "access", StringMarshalling = StringMarshalling.Utf8)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static safe partial int Access(string path, int mode);
}
