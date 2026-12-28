// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.CommandLine.Samples;

[Trait("Tier", "Functional")]
public sealed class CountLinesTests
{
    [Theory]
    [InlineData("CountLines.cs")]
    [InlineData("CountLines.fsx")]
    public async Task CountsLinesAndReportsAnEmptyOrMissingFile(string sample)
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var path = Path.Combine(directory.FullName, "three lines.txt");
            var token = TestContext.Current.CancellationToken;
            await File.WriteAllTextAsync(path, "first\r\n\nlast", token);
            var counted = await SampleProgram.RunSampleAsync(sample, SampleProgram.DefaultLimit, "count", path);
            counted.EnsureSuccess();
            Assert.Equal("3", counted.StandardOutput);
            Assert.Empty(counted.StandardError);

            var markdown = await SampleProgram.RunSampleAsync(sample, SampleProgram.DefaultLimit, "count", path, "-o", "markdown");
            markdown.EnsureSuccess();
            Assert.Equal("3", markdown.StandardOutput);

            var html = await SampleProgram.RunSampleAsync(sample, SampleProgram.DefaultLimit, "count", path, "--output", "html");
            html.EnsureSuccess();
            Assert.Contains("<p>3</p>", html.StandardOutput, StringComparison.Ordinal);

            await File.WriteAllTextAsync(path, "", token);
            var empty = await SampleProgram.RunSampleAsync(sample, SampleProgram.DefaultLimit, "count", path);
            Assert.Equal(1, empty.ExitCode);
            Assert.Equal("0", empty.StandardOutput);

            File.Delete(path);
            var missing = await SampleProgram.RunSampleAsync(sample, SampleProgram.DefaultLimit, "count", path);
            Assert.Equal(3, missing.ExitCode);
            Assert.Empty(missing.StandardOutput);
            Assert.Contains("three lines.txt", missing.StandardError, StringComparison.Ordinal);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [Theory]
    [InlineData("CountLines.cs")]
    [InlineData("CountLines.fsx")]
    public async Task RequiresAFileArgument(string sample)
    {
        var result = await SampleProgram.RunSampleAsync(sample, SampleProgram.DefaultLimit, "count");
        Assert.Equal(2, result.ExitCode);
        Assert.NotEmpty(result.StandardError);
    }
}
