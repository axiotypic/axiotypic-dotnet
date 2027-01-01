// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;
using System.IO.Compression;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Axiotypic.Benchmarking;

/// <summary>
/// The program of a comparison, built with the library of an older commit and the timing code of this checkout. It goes
/// into a temporary directory.
/// </summary>
internal sealed partial class OldVersion : IDisposable
{
    /// <summary>Where the shared code is, below the root of the repository.</summary>
    private const string Shared = "eng/benchmarks";

    private readonly DirectoryInfo _temporary = Directory.CreateTempSubdirectory("versions-");

    private OldVersion(string commit) => Commit = commit;

    internal string Commit { get; }

    /// <summary>The path of the built program.</summary>
    internal string Program { get; private set; } = "";

    /// <summary>
    /// Builds the program and compares it with this checkout. Returns the exit code: 2 when there is no such commit or the
    /// file exists, and 1 when the older library lacks something that the shared code needs.
    /// </summary>
    /// <param name="directory">The directory of Compare.cs in this checkout.</param>
    /// <param name="commit">A commit, tag or branch.</param>
    /// <param name="row">What a row of the table is, such as "model".</param>
    /// <param name="results">A new file for the results as data, or null.</param>
    /// <param name="machine">The first row of that file. This adds the older commit and the limit.</param>
    /// <param name="limit">The ratio of new to old above which a result is slower.</param>
    /// <param name="compare">
    /// Writes the table and returns the exit code. It gets what adds a row to the file, or null without a file.
    /// </param>
    /// <param name="output">Where the table goes.</param>
    internal static int Compare(string directory, string commit, string row, string? results, Func<Machine> machine, double limit,
        Func<OldVersion, Action<JsonObject>?, int> compare, TextWriter output)
    {
        var root = Run("git", "-C", directory, "rev-parse", "--show-toplevel");
        if (Machine.Output("git", "-C", root, "rev-parse", "--quiet", "--verify", "--end-of-options", commit + "^{commit}")
            is not { Length: > 12 } hash)
        {
            Console.Error.WriteLine($"Git has no commit '{commit}' here. Fetch it, or check the name.");
            return 2;
        }

        Action<JsonObject>? record = null;
        if (results is not null)
        {
            var header = machine().ToRow();
            header["baseline"] = hash[..12];
            header["limit"] = limit;
            // Each comparison is whole, so there is nothing to add to an earlier one. This comes before the build, so that
            // the file also says when the build cannot work.
            if (ResultFile.Create(results, header) is not { } file)
            {
                Console.Error.WriteLine($"{results} exists. Choose another file.");
                return 2;
            }

            record = added => file.Add([added.ToJsonString()]);
        }

        try
        {
            using var old = Build(root, directory, hash[..12]);
            return compare(old, record);
        }
        catch (InvalidDataException error)
        {
            // The table handles the errors of its own rows, so this one comes from the build.
            record?.Invoke(VersionTable.Incomparable(null, error.Message));
            return VersionTable.WriteIncomparable(commit, row, error.Message, output);
        }
    }

    private static OldVersion Build(string root, string directory, string commit)
    {
        var old = new OldVersion(commit);
        try
        {
            Console.Error.WriteLine($"Building {old.Commit}.");
            old.Compile(root, directory);
            return old;
        }
        catch
        {
            old.Dispose();
            throw;
        }
    }

    public void Dispose() => _temporary.Delete(recursive: true);

    private void Compile(string root, string directory)
    {
        var folder = RealPath(_temporary.FullName);
        var (archive, tree, build) = (Path.Combine(folder, "old.zip"), Path.Combine(folder, "old"), Path.Combine(folder, "build"));
        // Read the commit from Git and not from the checkout, which can hold edits.
        Run("git", "-C", root, "-c", "core.autocrlf=false", "archive", "--format=zip", "--output", archive, Commit);
        ZipFile.ExtractToDirectory(archive, tree);
        // Git gives the path below the root even when the checkout is behind a link.
        var program = Path.Combine(tree, Run("git", "-C", directory, "rev-parse", "--show-prefix"));
        Replace(directory, program);
        Replace(Path.Combine(directory, "Cases"), Path.Combine(program, "Cases"));
        Replace(Path.Combine(root, Shared), Path.Combine(tree, Shared));
        Replace(Path.Combine(root, Shared, "suite"), Path.Combine(tree, Shared, "suite"));

        // A project can be newer than the commit. Without it, the cases that need it do not compile, and the others do.
        var entry = Path.Combine(program, "Compare.cs");
        var lines = File.ReadAllLines(entry);
        File.WriteAllLines(entry, WithoutMissingProjects(lines, program));

        // The analyzers do not change the program. The code passed them, or will, in its own checkout.
        string[] command = ["build", entry, "-c", "Release", "-o", build, "-p:RunAnalyzers=false"];
        string output;
        while (!TryRun("dotnet", command, out output))
        {
            // The older library can lack a member that a case uses. Leave out that case and time the others.
            var cases = CasesWithErrors(output);
            if (cases.Length == 0)
            {
                if (IsIncompatible(output))
                {
                    Console.Error.WriteLine(output);
                    throw new InvalidDataException($"the timing code does not compile with the library of {Commit}");
                }

                throw new InvalidOperationException($"The build of {Commit} failed.\n{output}");
            }

            foreach (var name in cases)
            {
                Console.Error.WriteLine($"{Commit} cannot build {name}, so there is nothing to compare it with.");
                File.Delete(Path.Combine(program, "Cases", name));
            }
        }

        Program = Path.Combine(build, Path.GetFileName(Environment.ProcessPath!));
    }

    /// <summary>The lines of a program in a directory without the references to projects that do not exist.</summary>
    internal static IEnumerable<string> WithoutMissingProjects(IEnumerable<string> lines, string directory)
    {
        const string project = "#:project ";
        // The path can be that of the project file or of its directory.
        return lines.Where(line => !line.StartsWith(project, StringComparison.Ordinal)
            || Path.Exists(Path.Combine(directory, line[project.Length..].Trim())));
    }

    /// <summary>
    /// The files of the cases that did not compile, from the output of a build. It is empty when another file has an
    /// error too, because leaving out cases cannot repair that.
    /// </summary>
    internal static string[] CasesWithErrors(string output)
    {
        var files = CompilerError().Matches(output).Select(m => m.Groups["file"].Value.Replace('\\', '/').Split('/'))
            .ToArray();
        return files.All(parts => parts is [.., "Cases", _]) ? [.. files.Select(parts => parts[^1]).Distinct()] : [];
    }

    /// <summary>
    /// Whether the C# compiler refused the code. A build can also fail because the SDK or a package is missing, which says
    /// nothing about the two versions.
    /// </summary>
    internal static bool IsIncompatible(string output) => CSharpError().IsMatch(output);

    [GeneratedRegex(@"\(\d+,\d+\): error CS\d+:", RegexOptions.CultureInvariant)]
    private static partial Regex CSharpError();

    [GeneratedRegex(@"^\s*(?<file>\S.*?)\(\d+,\d+\): error ", RegexOptions.Multiline | RegexOptions.CultureInvariant)]
    private static partial Regex CompilerError();

    // Puts the C# files of one directory in the place of those of another. A file that has moved since must not stay.
    private static void Replace(string source, string target)
    {
        if (!Directory.Exists(source))
        {
            return;
        }

        Directory.CreateDirectory(target);
        foreach (var file in Directory.EnumerateFiles(target, "*.cs").ToArray())
        {
            File.Delete(file);
        }

        foreach (var file in Directory.EnumerateFiles(source, "*.cs"))
        {
            File.Copy(file, Path.Combine(target, Path.GetFileName(file)));
        }
    }

    // On a Mac, the path of the temporary directory goes through a link. A build that meets a folder under two names
    // loses the references between its projects. The operating system gives the current directory without links.
    private static string RealPath(string path)
    {
        var before = Environment.CurrentDirectory;
        Environment.CurrentDirectory = path;
        try
        {
            return Environment.CurrentDirectory;
        }
        finally
        {
            Environment.CurrentDirectory = before;
        }
    }

    private static string Run(string program, params string[] arguments) => TryRun(program, arguments, out var output) ? output
        : throw new InvalidOperationException($"'{program} {string.Join(' ', arguments)}' failed.\n{output}");

    private static bool TryRun(string program, string[] arguments, out string output)
    {
        var info = new ProcessStartInfo(program, arguments) { RedirectStandardOutput = true, UseShellExecute = false };
        using var process = Process.Start(info)!;
        output = process.StandardOutput.ReadToEnd().Trim();
        process.WaitForExit();
        return process.ExitCode == 0;
    }
}
