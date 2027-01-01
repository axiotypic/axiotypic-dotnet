// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics.Samples;

[Trait("Tier", "Functional")]
public sealed class SavedPowerTests
{
    private const string CSharp = "SavedPower.cs";
    private const string FSharp = "SavedPower.fsx";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <summary>One program writes the studies, and a program in the other language reads them in a new process.</summary>
    [Theory]
    [InlineData(CSharp, FSharp)]
    [InlineData(FSharp, CSharp)]
    public async Task EachProgramReadsTheStudiesOfTheOther(string writer, string reader)
    {
        var folder = Directory.CreateTempSubdirectory("saved-power-");
        try
        {
            await CheckAsync(writer, reader, Path.Combine(folder.FullName, "lesson.studies"));
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    private static async Task CheckAsync(string writer, string reader, string path)
    {
        var expected = await File.ReadAllLinesAsync(Path.Combine(SampleProgram.DirectoryFor("SavedPower"), "SavedPower.txt"), Token);
        Assert.NotEmpty(expected);

        Assert.Equal(expected, await RunAsync(writer));
        var bytes = await File.ReadAllBytesAsync(path, Token);
        Assert.Equal(expected, await RunAsync(reader));
        Assert.Equal(bytes, await File.ReadAllBytesAsync(path, Token));

        // A changed file stops the reader, so the reader does use the file.
        bytes[^1] ^= 1;
        await File.WriteAllBytesAsync(path, bytes, Token);
        var result = await SampleProgram.RunSampleAsync(reader, SampleProgram.DefaultLimit, path);
        Assert.NotEqual(0, result.ExitCode);

        // A save that was cut short can leave an empty file. The reader must not put new studies in its place.
        await File.WriteAllBytesAsync(path, [], Token);
        result = await SampleProgram.RunSampleAsync(reader, SampleProgram.DefaultLimit, path);
        Assert.NotEqual(0, result.ExitCode);
        Assert.Equal(0, new FileInfo(path).Length);

        async Task<string[]> RunAsync(string program)
        {
            var output = await SampleProgram.RunSampleAsync(program, SampleProgram.DefaultLimit, path);
            output.EnsureSuccess();
            return output.StandardOutput.Split('\n');
        }
    }
}
