// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using Axiotypic.Processes;

// The checks below start this program again as the one to stop.
if (args is ["wait"])
{
    Console.WriteLine($"{Environment.ProcessId}");
    Thread.Sleep(TimeSpan.FromMinutes(1));
    return;
}

if (RuntimeFeature.IsDynamicCodeSupported)
{
    throw new InvalidOperationException("The program was not published with Native AOT.");
}

IProcessRunner runner = new ProcessRunner();

var version = await runner.RunAsync(new ProcessCommand("git", ["--version"]));
version.EnsureSuccess();
version.EnsureCompleteOutput();
Require(version.StandardOutput.StartsWith("git version ", StringComparison.Ordinal), "the version that git wrote");

// Git removes the spaces at the end of each line, and the empty lines at the end of the text.
var stripped = await runner.RunForBytesAsync(new ProcessCommand("git", ["stripspace"]) { Input = "one  \ntwo\n\n\n" });
Require(stripped.StandardOutput.Span.SequenceEqual("one\ntwo\n"u8), "the bytes that git wrote");

var passed = new List<string>();
var failed = await runner.RunAsync(new ProcessCommand("git", ["no-such-command", "s3cret"])
{
    Environment = new Dictionary<string, string?> { ["LC_ALL"] = "C" },
    Redact = text => text.Replace("no-such-command", "***", StringComparison.Ordinal),
    OnLine = line => passed.Add(line.Content),
});
try
{
    failed.EnsureSuccess();
    throw new InvalidOperationException("Expected git to fail.");
}
catch (ProcessFailedException exception)
{
    Require(exception.Message.StartsWith("git failed with exit code 1: git: '***' is not a git command.", StringComparison.Ordinal), "the reason");
    Require(!exception.Message.Contains("s3cret", StringComparison.Ordinal), "a message without the arguments");
    Require(passed.SequenceEqual(failed.Lines.Select(line => line.Content)), "every line as it arrived");
}

var streamed = new List<string>();
var counted = await runner.RunForEachLineAsync(
    new ProcessCommand("git", ["stripspace"]) { Input = "one\ntwo\n" },
    async (line, token) =>
    {
        await Task.Delay(1, token);
        streamed.Add(line.Content);
    });
Require(counted.ExitCode is 0 && streamed.SequenceEqual(["one", "two"]), "each line without a copy in the result");

var saved = new List<string>();
var awaited = await runner.RunAsync(new ProcessCommand("git", ["stripspace"])
{
    Input = "one\ntwo\n",
    OnLineAsync = async (line, token) =>
    {
        await Task.Delay(1, token);
        saved.Add(line.Content);
    },
});
awaited.EnsureSuccess();
awaited.EnsureCompleteOutput();
Require(awaited.StandardOutput is "one\ntwo" && saved.SequenceEqual(["one", "two"]), "each line, and a copy in the result");

const string missing = "axiotypic-no-such-program";
Require(runner.Find(missing) is null && runner.Find("git") is { }, "git and no other program");
try
{
    _ = await runner.RunAsync(new ProcessCommand(missing));
    throw new InvalidOperationException("Expected no such program.");
}
catch (ProgramNotFoundException exception)
{
    Require(exception.Program == missing, "the name of the missing program");
}

try
{
    _ = await runner.RunAsync(new ProcessCommand(Environment.ProcessPath!, ["wait"]) { Timeout = TimeSpan.FromSeconds(2) });
    throw new InvalidOperationException("Expected a timeout.");
}
catch (ProcessTimeoutException exception)
{
    RequireStopped(exception.Result);
}

using var cancellation = new CancellationTokenSource();
try
{
    _ = await runner.RunAsync(new ProcessCommand(Environment.ProcessPath!, ["wait"]) { OnLine = _ => cancellation.Cancel() }, cancellation.Token);
    throw new InvalidOperationException("Expected a cancellation.");
}
catch (ProcessCanceledException exception)
{
    RequireStopped(exception.Result);
}

Require((await runner.RunInTerminalAsync(new ProcessCommand("git", ["--version"]))).ExitCode is 0, "a run in the terminal");

static void RequireStopped(ProcessResult result)
{
    // The output so far is the number of the process.
    var id = int.Parse(((ProcessTextResult)result).StandardOutput, null);
    Require(!result.IsStopIncomplete && !Process.TryGetProcessById(id, out _), "a program that was stopped");
}

static void Require(bool condition, string expected)
{
    if (!condition)
    {
        throw new InvalidOperationException($"Expected {expected}.");
    }
}
