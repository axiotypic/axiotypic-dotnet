// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.ComponentModel;

namespace Axiotypic.Sql.Deployment;

/// <summary>
/// Finds a program by its name on the path alone. The operating system and .NET also look in the current directory, so
/// a file in a checkout could otherwise run in place of sqlpackage and be given the database's credentials.
/// </summary>
internal static class ProgramPath
{
    private const int FileNotFound = 2;

    /// <summary>The program's full path. A path is returned as it is, and the settings allow only a full one.</summary>
    /// <exception cref="Win32Exception">No directory on the path has the program.</exception>
    public static string Resolve(string fileName) => Resolve(fileName, Environment.GetEnvironmentVariable("PATH"));

    internal static string Resolve(string fileName, string? path)
    {
        if (Path.GetFileName(fileName) != fileName)
        {
            return fileName;
        }

        string[] names = [fileName];
        if (OperatingSystem.IsWindows() && !fileName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
        {
            // A name that holds a dot may still lack its extension, as my.tool does for my.tool.exe.
            names = Path.HasExtension(fileName) ? [fileName, fileName + ".exe"] : [fileName + ".exe"];
        }

        return (path ?? "").Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(directory => OperatingSystem.IsWindows() ? directory.Trim('"') : directory)
            // A relative directory on the path is one beneath the current directory.
            .Where(Path.IsPathFullyQualified)
            .SelectMany(directory => names.Select(name => Path.Combine(directory, name)))
            .FirstOrDefault(IsProgram) ?? throw new Win32Exception(FileNotFound);
    }

    private static bool IsProgram(string path) =>
        File.Exists(path) &&
        (OperatingSystem.IsWindows() || (File.GetUnixFileMode(path) & (UnixFileMode.UserExecute | UnixFileMode.GroupExecute | UnixFileMode.OtherExecute)) is not 0);
}
