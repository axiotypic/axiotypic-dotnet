// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Testing;

namespace StudyDesigner.Core;

/// <summary>Runs a program that a page shows.</summary>
internal sealed class ShownProgram : IDisposable
{
    private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory("study-designer-");

    public void Dispose() => _directory.Delete(recursive: true);

    /// <summary>Runs the program and returns the lines that it prints.</summary>
    public async Task<string[]> RunAsync(string code)
    {
        // The program gets the libraries of this build in place of the published packages. It is outside the repository, so that
        // it has only the settings of a new project.
        var lines = code.Split('\n');
        var packages = lines.TakeWhile(line => line.StartsWith("#:package Axiotypic.", StringComparison.Ordinal)).Count();
        Assert.True(packages > 0, "The program needs a package.");
        await File.WriteAllTextAsync(Path.Combine(_directory.FullName, "Program.cs"), string.Join('\n', lines.Skip(packages)),
            TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(Path.Combine(_directory.FullName, "Directory.Build.props"), $"""
            <Project>
              <PropertyGroup><PublishAot>false</PublishAot><InvariantGlobalization>true</InvariantGlobalization></PropertyGroup>
              <ItemGroup>
                <Reference Include="{Path.Combine(AppContext.BaseDirectory, "Axiotypic.*.dll")}" />
                <Reference Include="{Path.Combine(AppContext.BaseDirectory, "System.Numerics.Tensors.dll")}" />
              </ItemGroup>
            </Project>
            """, TestContext.Current.CancellationToken);

        var result = await SampleProgram.RunAsync("dotnet", SampleProgram.DefaultLimit, TestContext.Current.CancellationToken,
            "run", "--file", Path.Combine(_directory.FullName, "Program.cs"));
        result.EnsureSuccess();

        // The invariant culture writes "80.1 %".
        return [.. result.StandardOutput.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Select(line => line.Replace(" %", "%", StringComparison.Ordinal))];
    }
}
