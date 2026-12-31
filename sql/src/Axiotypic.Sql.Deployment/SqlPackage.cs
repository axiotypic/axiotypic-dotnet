// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Text.RegularExpressions;
using Axiotypic.Processes;

namespace Axiotypic.Sql.Deployment;

/// <summary>A publish's result. A failure is a result because only the caller knows what it means.</summary>
internal sealed record PublishRunResult(bool Succeeded, string Output, DatabaseIdentity? Created = null);

/// <summary>Runs sqlpackage as the settings say, and writes what it prints to the log.</summary>
internal sealed partial class SqlPackage(SqlPackageSettings settings, TextWriter log, IProcessRunner runner)
{
    private const string VersionVariable = "DacVersion";
    private const string VersionVariableUse = $"$({VersionVariable})";

    /// <summary>What sqlpackage and the Azure CLI write in. On Windows, that is the console's code page.</summary>
    internal static Encoding ConsoleEncoding => OperatingSystem.IsWindows() ? Console.OutputEncoding : Encoding.UTF8;

    /// <summary>
    /// The arguments a publish of <paramref name="dacpac"/> takes beside its profile: the settings' own, the
    /// DACPAC's version when the model declares the <c>DacVersion</c> variable, and the allowance for data loss.
    /// </summary>
    /// <exception cref="SqlDeploymentException">See <see cref="VersionVariableProblem"/>.</exception>
    public IReadOnlyList<string> Overrides(Dacpac dacpac, bool allowDataLoss)
    {
        if (VersionVariableProblem(dacpac) is { } problem)
        {
            throw new SqlDeploymentException($"{dacpac.FileName} {problem}");
        }

        List<string> overrides = [.. settings.Properties];
        if (dacpac.Version is { } version && dacpac.DeclaresSqlCmdVariable(VersionVariable))
        {
            overrides.Add($"/v:{VersionVariable}={version}");
        }

        if (allowDataLoss)
        {
            overrides.Add("/p:BlockOnPossibleDataLoss=False");
        }

        return overrides;
    }

    /// <summary>
    /// What is wrong with a DACPAC whose scripts use the variable without declaring it, or <see langword="null"/>.
    /// sqlpackage finds out only when a publish has started and reaches the script.
    /// </summary>
    public static string? VersionVariableProblem(Dacpac dacpac) =>
        !dacpac.DeclaresSqlCmdVariable(VersionVariable) &&
        (dacpac.PreDeployment.Contains(VersionVariableUse, StringComparison.OrdinalIgnoreCase) || dacpac.PostDeployment.Contains(VersionVariableUse, StringComparison.OrdinalIgnoreCase))
            ? $"has a deployment script that uses {VersionVariableUse}, as each once-only step does, but the SQL project does not declare the variable. " +
                $"Add <SqlCmdVariable Include=\"{VersionVariable}\"><DefaultValue>0.0.0.0</DefaultValue></SqlCmdVariable> to the project's items."
            : null;

    /// <summary>The version a step in <paramref name="dacpac"/> journals.</summary>
    public static string JournaledVersion(Dacpac dacpac) =>
        dacpac.Version is { } version && dacpac.DeclaresSqlCmdVariable(VersionVariable) ? version : "0.0.0.0";

    public async Task<string> GetVersionAsync(CancellationToken cancellationToken)
    {
        var (exitCode, output) = await RunAsync(["/Version"], secretArguments: null, text => text, cancellationToken).ConfigureAwait(false);
        var version = output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).LastOrDefault();
        return exitCode is 0 && version is { }
            ? version
            : throw new SqlDeploymentException(
                $"sqlpackage did not run as '{string.Join(' ', [settings.FileName, .. settings.Arguments])}' (exit code {exitCode}): {Explain(output)}");
    }

    /// <summary>
    /// Runs an action that writes documents. Each must be new and hold something, because sqlpackage can fail and
    /// still exit with 0.
    /// </summary>
    public async Task RunActionAsync(
        string action,
        string dacpacPath,
        string profilePath,
        SqlServerTarget target,
        IEnumerable<string> overrides,
        string outputPath,
        CancellationToken cancellationToken,
        string? deployReportPath = null)
    {
        File.Delete(outputPath);
        if (deployReportPath is { })
        {
            File.Delete(deployReportPath);
        }

        var targetArguments = await target.SqlPackageArgumentsAsync(cancellationToken).ConfigureAwait(false);
        await log.WriteLineAsync($"sqlpackage /Action:{action} -> {Path.GetFileName(outputPath)}".AsMemory(), cancellationToken).ConfigureAwait(false);
        string[] outputs = deployReportPath is null
            ? [$"/OutputPath:{outputPath}"]
            : [$"/DeployScriptPath:{outputPath}", $"/DeployReportPath:{deployReportPath}"];
        string[] arguments =
        [
            $"/Action:{action}",
            $"/SourceFile:{dacpacPath}",
            $"/Profile:{profilePath}",
            .. outputs,
            "/OverwriteFiles:True",
            .. overrides,
        ];
        var (exitCode, output) = await RunAsync(arguments, targetArguments, target.Redact, cancellationToken).ConfigureAwait(false);
        await log.WriteAsync(output.AsMemory(), cancellationToken).ConfigureAwait(false);
        if (exitCode is not 0)
        {
            throw new SqlDeploymentException($"sqlpackage /Action:{action} failed (exit code {exitCode}): {Explain(output)}");
        }

        foreach (var path in (string?[])[outputPath, deployReportPath])
        {
            if (path is { } && (!File.Exists(path) || new FileInfo(path).Length is 0))
            {
                throw new SqlDeploymentException($"sqlpackage /Action:{action} exited 0 but wrote nothing to {path}.");
            }
        }
    }

    /// <summary>
    /// Publishes. Each line sqlpackage prints reaches <paramref name="logPath"/> as it arrives, so a publish that
    /// stops part-way still leaves a record of what it ran. A file that stops taking lines does not stop the publish.
    /// </summary>
    public async Task<PublishRunResult> PublishAsync(
        string dacpacPath,
        string profilePath,
        SqlServerTarget target,
        IEnumerable<string> overrides,
        string logPath,
        CancellationToken cancellationToken)
    {
        var targetArguments = await target.SqlPackageArgumentsAsync(cancellationToken).ConfigureAwait(false);
        await log.WriteLineAsync($"sqlpackage /Action:Publish -> {target.DatabaseName}".AsMemory(), cancellationToken).ConfigureAwait(false);
        string[] arguments =
        [
            "/Action:Publish",
            $"/SourceFile:{dacpacPath}",
            $"/Profile:{profilePath}",
            .. overrides,
        ];
        var file = BestEffortWriter.ToFile(logPath);
        await using (file.ConfigureAwait(false))
        {
            var (exitCode, output) = await RunAsync(
                arguments,
                targetArguments,
                target.Redact,
                cancellationToken,
                line =>
                {
                    file.WriteLine(line);
                    log.WriteLine(line);
                })
                .ConfigureAwait(false);
            if (file.Failure is { } failure)
            {
                await log.WriteLineAsync($"{logPath} is incomplete: {failure.Message}".AsMemory(), CancellationToken.None).ConfigureAwait(false);
            }

            return new PublishRunResult(exitCode is 0, output);
        }
    }

    /// <summary>
    /// Why sqlpackage failed, from what it printed. It prints the whole batch that failed after the error, so the last
    /// lines can be no more than the end of a script. Its errors come first, so that a warning about data loss never
    /// crowds them out.
    /// </summary>
    internal static string Explain(string output)
    {
        const int MaximumMessages = 3;
        // Progress comes from another stream, so it can be anywhere, even between an error and its script.
        var lines = output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(line => !ProgressLine().IsMatch(line))
            .ToArray();
        var errors = new List<string>();
        var warnings = new List<string>();
        var index = 0;
        while (index < lines.Length)
        {
            var start = index++;
            var line = lines[start];
            // SQL72045 gives the script, and no reason.
            if (!MessageStart().IsMatch(line) || line.StartsWith("Error SQL72045:", StringComparison.Ordinal))
            {
                continue;
            }

            // Join the continuation lines once. Appending to a string would copy a long error for every line.
            while (index < lines.Length && !MessageStart().IsMatch(lines[index]))
            {
                index++;
            }

            var messages = line.StartsWith("Error ", StringComparison.Ordinal) ? errors : warnings;
            if (messages.Count < MaximumMessages)
            {
                messages.Add(string.Join(' ', lines, start, index - start));
            }
        }

        // Without a numbered error, such as when it cannot sign in, sqlpackage gives the reason last.
        var chosen = errors.Count > 0 ? errors.Concat(warnings).Take(MaximumMessages) : lines.TakeLast(5);
        var explanation = string.Join(' ', chosen);
        return explanation is [.., not ('.' or '!' or '?')] ? $"{explanation}." : explanation;
    }

    /// <summary>Whether a run ended with something that could not be stopped, and that may still change the database.</summary>
    internal static bool MayStillRun(Exception exception) =>
        exception is ProcessStopException or ProcessCanceledException { Result.IsStopIncomplete: true };

    // The arguments that carry a credential go in a response file only its owner can read, not on the command
    // line, where any process on the machine could read them.
    private async Task<(int ExitCode, string Output)> RunAsync(
        IEnumerable<string> arguments,
        IEnumerable<string>? secretArguments,
        Func<string, string> redact,
        CancellationToken cancellationToken,
        Action<string>? onLine = null)
    {
        string? responsePath = null;
        try
        {
            List<string> all = [.. settings.Arguments, .. arguments];
            if (secretArguments is { })
            {
                var bytes = EncodeResponseFile(secretArguments);
                var path = Path.Combine(Path.GetTempPath(), $"axiotypic-sql-{Guid.NewGuid():N}.rsp");
                var stream = CreateResponseFile(path);
                responsePath = path;
                await using (stream.ConfigureAwait(false))
                {
                    await stream.WriteAsync(bytes, cancellationToken).ConfigureAwait(false);
                }

                all.Add($"@{path}");
            }

            var result = await runner.RunAsync(
                new ProcessCommand(settings.FileName, all)
                {
                    WorkingDirectory = settings.WorkingDirectory,
                    Encoding = ConsoleEncoding,
                    Redact = redact,
                    OnLine = line => onLine?.Invoke(line.Content),
                },
                cancellationToken).ConfigureAwait(false);
            // sqlpackage itself can have ended with 0 while something that it started goes on.
            return result.IsStopIncomplete
                ? throw new ProcessCanceledException(result, cancellationToken)
                : (result.ExitCode, string.Concat(result.Lines.Select(line => line.Content + Environment.NewLine)));
        }
        catch (ProcessStartException exception)
        {
            throw new SqlDeploymentException(
                $"{exception.Message} Install sqlpackage with 'dotnet tool install --global microsoft.sqlpackage', or name it in the settings.",
                exception);
        }
        catch (Exception exception) when (MayStillRun(exception))
        {
            await log.WriteLineAsync(exception.Message.AsMemory(), CancellationToken.None).ConfigureAwait(false);
            throw;
        }
        finally
        {
            if (responsePath is { } && !TemporaryFiles.TryDelete(new FileInfo(responsePath)))
            {
                await log.WriteLineAsync($"{responsePath} could not be deleted. It holds what sqlpackage signed in with, so delete it.".AsMemory(), CancellationToken.None).ConfigureAwait(false);
            }
        }
    }

    private static FileStream CreateResponseFile(string path)
    {
        if (OperatingSystem.IsWindows())
        {
            // A shared temporary directory can grant other accounts read access at creation.
            using var identity = WindowsIdentity.GetCurrent();
            var security = new FileSecurity();
            security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
            security.AddAccessRule(new FileSystemAccessRule(identity.User!, FileSystemRights.FullControl, AccessControlType.Allow));
            return new FileInfo(path).Create(FileMode.CreateNew, FileSystemRights.Write, FileShare.None, 4096, FileOptions.None, security);
        }

        return new FileStream(path, new FileStreamOptions
        {
            Mode = FileMode.CreateNew,
            Access = FileAccess.Write,
            Share = FileShare.None,
            UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite,
        });
    }

    private static byte[] EncodeResponseFile(IEnumerable<string> arguments)
    {
        var builder = new StringBuilder();
        foreach (var argument in arguments)
        {
            if (argument.Contains('\0', StringComparison.Ordinal))
            {
                throw new SqlDeploymentException("A sqlpackage argument contains a null character.");
            }

            _ = builder.Append(EncodeResponseArgument(argument)).Append('\n');
        }

        return Encoding.UTF8.GetBytes(builder.ToString());
    }

    // sqlpackage reads a response file one character at a time. \" gives a quote without ending the quoted text,
    // but the quote then ends it anyway, so each quote is written \"" to end and reopen it. A backslash that would
    // touch the closing quote goes after it instead.
    internal static string EncodeResponseArgument(string argument)
    {
        var trimmed = argument.TrimEnd('\\');
        var trailingBackslashes = argument[trimmed.Length..];
        return $"\"{EscapeResponseQuotes(trimmed)}\"{trailingBackslashes}";
    }

    internal static string EscapeResponseQuotes(string argument) => argument.Replace("\"", "\\\"\"", StringComparison.Ordinal);

    [GeneratedRegex(
        @"^(?:Time elapsed \d|An error occurred while the batch was being executed\.$|(?:Initializing deployment|Analyzing deployment plan|Updating database) \((?:Start|Complete|Failed)\)$)",
        RegexOptions.CultureInvariant)]
    private static partial Regex ProgressLine();

    // A script's PRINT can write "Msg 1," or "***" at the start of a line, so neither starts a message.
    [GeneratedRegex(@"^(?:Error|Warning) SQL\d+:", RegexOptions.CultureInvariant)]
    private static partial Regex MessageStart();
}
