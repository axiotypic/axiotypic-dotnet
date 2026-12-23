// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.ComponentModel;
using System.Text;

namespace Axiotypic.Sql.Deployment;

/// <summary>A publish's result. A failure is a result because only the caller knows what it means.</summary>
internal sealed record PublishRunResult(bool Succeeded, string Output, DatabaseIdentity? Created = null);

/// <summary>Runs sqlpackage as the settings say, and writes what it prints to the log.</summary>
internal sealed class SqlPackage(SqlPackageSettings settings, TextWriter log)
{
    private const string VersionVariable = "DacVersion";
    private const string VersionVariableUse = $"$({VersionVariable})";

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
                $"sqlpackage did not run as '{string.Join(' ', [settings.FileName, .. settings.Arguments])}' (exit code {exitCode}): {LastLines(output)}");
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

        await target.RefreshAsync(cancellationToken).ConfigureAwait(false);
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
        var (exitCode, output) = await RunAsync(arguments, target.SqlPackageArguments(), target.Redact, cancellationToken).ConfigureAwait(false);
        await log.WriteAsync(output.AsMemory(), cancellationToken).ConfigureAwait(false);
        if (exitCode is not 0)
        {
            throw new SqlDeploymentException($"sqlpackage /Action:{action} failed (exit code {exitCode}): {LastLines(output)}");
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
        await target.RefreshAsync(cancellationToken).ConfigureAwait(false);
        await log.WriteLineAsync($"sqlpackage /Action:Publish -> {target.Database}".AsMemory(), cancellationToken).ConfigureAwait(false);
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
                target.SqlPackageArguments(),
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

    internal static string LastLines(string output) =>
        string.Join(" / ", output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).TakeLast(5));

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

            return await ChildProcess.RunAsync(settings.FileName, all, settings.WorkingDirectory, redact, onLine, cancellationToken).ConfigureAwait(false);
        }
        catch (Win32Exception exception)
        {
            throw new SqlDeploymentException(
                $"'{settings.FileName}' could not be started: {exception.Message}. Install sqlpackage with 'dotnet tool install --global microsoft.sqlpackage', or name it in the settings.",
                exception);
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
        var options = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write, Share = FileShare.None };
        if (!OperatingSystem.IsWindows())
        {
            options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        }

        return new FileStream(path, options);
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
        return $"\"{trimmed.Replace("\"", "\\\"\"", StringComparison.Ordinal)}\"{trailingBackslashes}";
    }
}
