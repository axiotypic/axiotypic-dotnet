// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Processes.Tests;

/// <summary>Where a program is looked for.</summary>
public sealed class ProgramPathTests
{
    private const string Tool = "axiotypic-no-such-tool";

    private static string ToolFile => OperatingSystem.IsWindows() ? $"{Tool}.exe" : Tool;

    [Fact]
    public void A_name_is_found_in_the_first_directory_of_PATH_that_has_it()
    {
        using var first = new TestDirectory();
        using var second = new TestDirectory();
        using var third = new TestDirectory();
        var expected = second.AddProgram(ToolFile);
        third.AddProgram(ToolFile);

        Assert.Equal(expected, ProgramPath.Find(Tool, Join(first.FullName, second.FullName, third.FullName)));
        Assert.Null(ProgramPath.Find(Tool, first.FullName));
        Assert.Null(ProgramPath.Find(Tool, ""));
        Assert.Null(ProgramPath.Find(Tool, null));
    }

    [Fact]
    public void A_relative_directory_in_PATH_is_ignored()
    {
        using var directory = new TestDirectory();
        directory.AddProgram(ToolFile);
        var relative = Path.GetRelativePath(Environment.CurrentDirectory, directory.FullName);
        // Another drive has no relative path on Windows.
        Assert.SkipWhen(Path.IsPathFullyQualified(relative), "The temporary directory is on another drive.");

        Assert.Null(ProgramPath.Find(Tool, relative));
    }

    [Fact]
    public void A_quoted_directory_on_Windows_can_contain_a_semicolon()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Only Windows quotes directories in PATH.");
        using var directory = new TestDirectory();
        var prefix = Directory.CreateDirectory(Path.Combine(directory.FullName, "tools")).FullName;
        var whole = Directory.CreateDirectory($"{prefix};other").FullName;
        directory.AddProgram(Path.Combine(prefix, ToolFile));
        var expected = directory.AddProgram(Path.Combine(whole, ToolFile));

        Assert.Equal(expected, ProgramPath.Find(Tool, Join(".", $" \"{whole}\" ", prefix)));
        Assert.Null(ProgramPath.Find(Tool, $"\"{whole}"));
        Assert.Null(ProgramPath.Find(Tool, $"\"{prefix}\"trailing"));
    }

    [Fact]
    public void A_stray_quote_does_not_hide_the_next_directory_on_Windows()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Only Windows quotes directories in PATH.");
        using var first = new TestDirectory();
        using var next = new TestDirectory();
        first.AddProgram(ToolFile);
        var expected = next.AddProgram(ToolFile);

        Assert.Equal(expected, ProgramPath.Find(Tool, Join($"{first.FullName}\"", next.FullName)));
        Assert.Equal(expected, ProgramPath.Find(Tool, Join($"{first.FullName}\"more", $"\"{next.FullName}\"")));
        Assert.Null(ProgramPath.Find(Tool, Join($"\"{first.FullName}", next.FullName)));
    }

    [Fact]
    public void A_space_is_part_of_a_directory_in_PATH_on_Unix()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows has no directory whose name ends in a space.");
        using var directory = new TestDirectory();
        directory.AddProgram(ToolFile);
        var other = Directory.CreateDirectory($"{directory.FullName}/other ").FullName;
        File.Copy(Path.Combine(directory.FullName, ToolFile), Path.Combine(other, ToolFile));

        // The first is a relative path.
        Assert.Null(ProgramPath.Find(Tool, $" {directory.FullName}"));
        Assert.Null(ProgramPath.Find(Tool, $"{directory.FullName} "));
        Assert.Equal(Path.Combine(other, ToolFile), ProgramPath.Find(Tool, other));
    }

    // Both places are where .NET looks before PATH. The test program looks, because it has a current directory of its own.
    [Fact]
    [Trait("Tier", "Functional")]
    public async Task Neither_the_current_directory_nor_the_programs_own_is_searched()
    {
        using var current = new TestDirectory();
        using var onPath = new TestDirectory();
        current.AddProgram(ToolFile);
        var command = TestProgram.Command($"find:{Tool}", $"find:{TestProgram.Name}");

        var missing = await RunAsync($"{Path.PathSeparator}.{Path.PathSeparator}");
        var expected = onPath.AddProgram(ToolFile);
        var found = await RunAsync(Join(".", onPath.FullName));

        Assert.Equal(["(none)", "(none)"], missing);
        Assert.Equal([expected, "(none)"], found);

        async Task<IEnumerable<string>> RunAsync(string path)
        {
            var result = await new ProcessRunner().RunAsync(
                new ProcessCommand(command.Program, command.Arguments)
                {
                    WorkingDirectory = current.FullName,
                    // The test program needs the rest of PATH for nothing but .NET, which it finds by other means.
                    Environment = new Dictionary<string, string?> { ["PATH"] = path },
                },
                TestContext.Current.CancellationToken).InTime();
            result.EnsureSuccess();
            return result.Lines.Select(line => line.Content);
        }
    }

    [Fact]
    public void A_full_path_is_used_as_it_is()
    {
        using var directory = new TestDirectory();
        var file = directory.AddProgram(ToolFile);

        Assert.Equal(file, new ProcessRunner().Find(file));
        Assert.Null(new ProcessRunner().Find(Path.Combine(directory.FullName, $"other-{ToolFile}")));
        Assert.Null(new ProcessRunner().Find(directory.FullName + (OperatingSystem.IsWindows() ? ".exe" : "")));
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData(".")]
    [InlineData("..")]
    [InlineData("./tool")]
    [InlineData("bin/tool")]
    [InlineData("../tool")]
    [InlineData("tool/")]
    [InlineData("to\0ol")]
    public void A_relative_path_is_an_error(string program)
    {
        Assert.Throws<ArgumentException>(nameof(program), () => new ProcessRunner().Find(program));
        Assert.Throws<ArgumentException>(nameof(program), () => new ProcessCommand(program));
    }

    [Theory]
    [InlineData(@".\tool.exe")]
    [InlineData(@"\tools\tool.exe")]
    [InlineData("C:tool.exe")]
    public void A_path_that_depends_on_the_current_drive_or_directory_is_an_error_on_Windows(string program)
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Only Windows has drives.");

        Assert.Throws<ArgumentException>(nameof(program), () => new ProcessRunner().Find(program));
    }

    [Fact]
    public async Task A_program_that_is_missing_is_named()
    {
        var runner = new ProcessRunner();
        var missingFile = Path.Combine(Path.GetTempPath(), Tool, ToolFile);

        var name = await Assert.ThrowsAsync<ProgramNotFoundException>(() => runner.RunAsync(new ProcessCommand(Tool), TestContext.Current.CancellationToken));
        var path = await Assert.ThrowsAsync<ProgramNotFoundException>(() => runner.RunAsync(new ProcessCommand(missingFile), TestContext.Current.CancellationToken));

        Assert.Null(runner.Find(Tool));
        Assert.Equal(Tool, name.Program);
        Assert.Equal($"'{Tool}' was not found in PATH.", name.Message);
        Assert.Equal($"'{missingFile}' does not exist.", path.Message);
    }

    [Fact]
    public void A_file_that_nobody_may_run_is_not_a_program_on_Unix()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows has no such permission.");
        using var first = new TestDirectory();
        using var second = new TestDirectory();
        first.AddProgram(Tool, isExecutable: false);
        var expected = second.AddProgram(Tool);

        Assert.Equal(expected, ProgramPath.Find(Tool, Join(first.FullName, second.FullName)));
    }

    [Fact]
    public void A_file_that_only_another_user_may_run_is_passed_over_on_Unix()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows has no such permission.");
        Assert.SkipWhen(Environment.IsPrivilegedProcess, "Root may run what anyone may run.");
        using var first = new TestDirectory();
        using var second = new TestDirectory();
        var othersOnly = first.AddProgram(Tool);
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(othersOnly, UnixFileMode.UserRead | UnixFileMode.OtherExecute);
        }

        var expected = second.AddProgram(Tool);

        Assert.Equal(expected, ProgramPath.Find(Tool, Join(first.FullName, second.FullName)));
    }

    [Theory]
    [InlineData("tool", "tool.exe")]
    [InlineData("tool", "tool.com")]
    [InlineData("tool.exe", "tool.exe")]
    [InlineData("tool.COM", "tool.COM")]
    [InlineData("my.tool", "my.tool.exe")]
    public void A_name_can_leave_out_the_extension_on_Windows(string name, string file)
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Only Windows has these extensions.");
        using var directory = new TestDirectory();
        directory.AddProgram("tool.cmd");
        directory.AddProgram("tool.txt");
        var expected = directory.AddProgram(file);

        Assert.Equal(expected, ProgramPath.Find(name, $"\"{directory.FullName}\""), ignoreCase: true);
    }

    [Theory]
    [InlineData("tool", "tool.cmd")]
    [InlineData("tool", "tool.bat")]
    [InlineData("tool.cmd", "tool.cmd")]
    [InlineData("tool.BAT", "tool.bat")]
    public void A_batch_file_is_refused_with_the_reason_on_Windows(string name, string file)
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Only Windows has batch files.");
        using var directory = new TestDirectory();
        var path = directory.AddProgram(file);

        var byName = Assert.Throws<ProcessStartException>(() => ProgramPath.Find(name, directory.FullName));
        var byPath = Assert.Throws<ProcessStartException>(() => new ProcessRunner().Find(path));

        Assert.Equal(name, byName.Program);
        Assert.All([byName, byPath], exception =>
        {
            Assert.Contains("is a batch file", exception.Message, StringComparison.Ordinal);
            Assert.Contains("cmd.exe would run it and parse the arguments again", exception.Message, StringComparison.Ordinal);
        });
    }

    [Theory]
    [InlineData("tool.ps1")]
    [InlineData("tool")]
    // Windows leaves out a dot or a space at the end of a name, so this is a batch file too.
    [InlineData("tool.cmd.")]
    public void A_path_to_any_other_file_is_refused_on_Windows(string file)
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Any file can be a program elsewhere.");
        using var directory = new TestDirectory();
        directory.AddProgram(file);

        Assert.Throws<ProcessStartException>(() => new ProcessRunner().Find(Path.Combine(directory.FullName, file)));
    }

    private static string Join(params string[] directories) => string.Join(Path.PathSeparator, directories);
}
