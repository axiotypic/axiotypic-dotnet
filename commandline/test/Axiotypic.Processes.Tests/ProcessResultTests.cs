// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;

namespace Axiotypic.Processes.Tests;

/// <summary>What the checks of a result look at, on results that a test makes itself.</summary>
public sealed class ProcessResultTests
{
    /// <summary>Each kind of result, with each answer to the three questions.</summary>
    public static MatrixTheoryData<string, int, bool, bool> Results => new(["text", "bytes", "uncaptured"], [0, 3, -1], [false, true], [false, true]);

    [Theory]
    [MemberData(nameof(Results))]
    public void Each_check_looks_at_one_thing(string kind, int exitCode, bool isOutputIncomplete, bool isStopIncomplete)
    {
        var result = Create(kind, exitCode, isOutputIncomplete, isStopIncomplete);

        Assert.Equal(exitCode is 0, result.IsSuccess);
        Assert.Equal(!isOutputIncomplete, result.IsOutputComplete);
        Assert.Equal(isStopIncomplete, result.IsStopIncomplete);

        var failure = Record.Exception(result.EnsureSuccess);
        if (exitCode is 0)
        {
            Assert.Null(failure);
        }
        else
        {
            Assert.Same(result, Assert.IsType<ProcessFailedException>(failure).Result);
        }

        var incomplete = Record.Exception(result.EnsureCompleteOutput);
        if (isOutputIncomplete)
        {
            Assert.Same(result, Assert.IsType<ProcessOutputIncompleteException>(incomplete).Result);
        }
        else
        {
            Assert.Null(incomplete);
        }
    }

    [Fact]
    public void Incomplete_output_is_described_without_repeating_it()
    {
        var exception = Assert.Throws<ProcessOutputIncompleteException>(Create("text", 0, isOutputIncomplete: true, isStopIncomplete: false).EnsureCompleteOutput);

        Assert.Equal("The output of git may be incomplete, because the run was stopped.", exception.Message);
        Assert.DoesNotContain("s3cret", exception.ToString(), StringComparison.Ordinal);
        Assert.Equal("s3cret", Assert.IsType<ProcessTextResult>(exception.Result).StandardOutput);
        Assert.Equal(
            "The output of git may be incomplete, because the run was stopped. The program, or something that it started, could not be stopped and may still be running.",
            new ProcessOutputIncompleteException(Create("text", 0, isOutputIncomplete: true, isStopIncomplete: true)).Message);
        Assert.Throws<ArgumentNullException>("result", () => new ProcessOutputIncompleteException(null!));
    }

    private static ProcessResult Create(string kind, int exitCode, bool isOutputIncomplete, bool isStopIncomplete) => kind switch
    {
        "text" => new ProcessTextResult("git", exitCode, [new ProcessOutputLine("s3cret", standardError: false), new ProcessOutputLine("s3cret error", standardError: true)]) { IsOutputIncomplete = isOutputIncomplete, IsStopIncomplete = isStopIncomplete },
        "bytes" => new ProcessBytesResult("git", exitCode, "s3cret"u8.ToArray(), "s3cret error"u8.ToArray()) { IsOutputIncomplete = isOutputIncomplete, IsStopIncomplete = isStopIncomplete },
        _ => new ProcessResult("git", exitCode) { IsOutputIncomplete = isOutputIncomplete, IsStopIncomplete = isStopIncomplete },
    };
}
