// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text;
using Axiotypic.Content;

namespace Axiotypic.CommandLine.Tests;

public sealed class ProgressTerminalTests
{
    internal static ProgressTerminal Terminal(int width = 80, int height = 24, bool escapes = true)
    {
        var console = new TestConsole(TextWriter.Null)
        {
            WindowWidth = width,
            WindowHeight = height,
            AcceptsEscapes = escapes,
            OutputEncoding = TextWriter.Null.Encoding,
        };
        return ProgressTerminal.For(console.Error, console, "xterm")!;
    }

    [Fact]
    public void Standard_error_can_show_progress_even_when_the_result_is_redirected()
    {
        using var error = new StringWriter();
        var console = new TestConsole(error);
        var terminal = ProgressTerminal.For(error, console, "xterm");

        Assert.NotNull(terminal);
        Assert.True(terminal.UsesEscapes);
        Assert.Equal((79, 24), terminal.Size);
        Assert.Equal(new TerminalSettings { Encoding = error.Encoding }, TerminalSettings.For(error, console));
    }

    [Fact]
    public void A_log_or_a_dumb_terminal_does_not_even_ask_for_escapes()
    {
        using var error = new StringWriter();
        using var other = new StringWriter();
        var console = new TestConsole(error);
        Assert.Null(ProgressTerminal.For(other, console, "xterm"));
        Assert.Null(ProgressTerminal.For(error, console, "dumb"));
        console.IsErrorRedirected = true;
        Assert.Null(ProgressTerminal.For(error, console, "xterm"));
        console.IsErrorRedirected = false;
        console.OutputEncoding = Encoding.UTF8;
        Assert.Null(ProgressTerminal.For(error, console, "xterm"));

        Assert.False(console.AskedForEscapes);
    }

    [Theory]
    [InlineData(10, 3, 9, 3)]
    [InlineData(1, 1, 0, 1)]
    [InlineData(null, 2, 0, 2)]
    [InlineData(40, null, 39, 0)]
    public void The_display_checks_the_size_again_for_each_drawing(int? width, int? height, int columns, int rows)
    {
        using var error = new StringWriter();
        var console = new TestConsole(error);
        var terminal = ProgressTerminal.For(error, console, "xterm");
        Assert.NotNull(terminal);
        Assert.Equal((79, 24), terminal.Size);

        console.WindowWidth = width;
        console.WindowHeight = height;

        Assert.Equal((columns, rows), terminal.Size);
    }

    [Fact]
    public void A_terminal_that_refuses_escapes_can_redraw_one_line()
    {
        using var error = new StringWriter();
        var console = new TestConsole(error) { AcceptsEscapes = false };
        var terminal = ProgressTerminal.For(error, console, "xterm");

        Assert.NotNull(terminal);
        Assert.False(terminal.UsesEscapes);
        Assert.Equal((79, 1), terminal.Size);
    }

    internal sealed class TestConsole(TextWriter error) : IConsole, IProgressConsole
    {
        public TextWriter Out => TextWriter.Null;

        public bool IsOutputRedirected => true;

        public TextWriter Error => error;

        public bool IsErrorRedirected { get; set; }

        public Encoding OutputEncoding { get; set; } = Encoding.Unicode;

        public int? WindowWidth { get; set; } = 80;

        public int? WindowHeight { get; set; } = 24;

        public (int? Width, int? Height) ErrorWindow => (WindowWidth, WindowHeight);

        public bool AcceptsEscapes { get; init; } = true;

        public bool AskedForEscapes { get; private set; }

        public bool TryUseEscapes() => throw new InvalidOperationException("The display must not change standard output.");

        public bool TryUseErrorEscapes()
        {
            AskedForEscapes = true;
            return AcceptsEscapes;
        }
    }
}
