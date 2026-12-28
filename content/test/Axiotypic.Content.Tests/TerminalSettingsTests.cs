// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text;

namespace Axiotypic.Content.Tests;

/// <summary>What the settings find out about an output. A stand-in answers for the console.</summary>
public sealed class TerminalSettingsTests
{
    [Fact]
    public void ATerminalGivesItsEncodingAndEscapesAndAWidthThatLeavesOneColumnFree()
    {
        var console = new FakeConsole();

        Assert.Equal(
            new TerminalSettings { Width = 79, Encoding = console.Out.Encoding, UsesEscapes = true },
            TerminalSettings.For(console.Out, console));
    }

    [Fact]
    public void AnOutputThatIsNotATerminalGivesPlainTextAndDoesNotChangeTheConsole()
    {
        using var other = new StreamWriter(Stream.Null, Encoding.UTF8);
        using var memory = new StringWriter();
        FakeConsole[] consoles = [new() { IsOutputRedirected = true }, new(), new() { Out = memory }];
        TextWriter[] outputs = [consoles[0].Out, other, memory];
        for (var index = 0; index < consoles.Length; index++)
        {
            Assert.Equal(
                new TerminalSettings { Encoding = outputs[index].Encoding },
                TerminalSettings.For(outputs[index], consoles[index]));
            Assert.Equal(0, consoles[index].Asked);
        }
    }

    [Theory]
    [InlineData(null)]
    [InlineData(0)]
    [InlineData(1)]
    public void AConsoleThatGivesNoUsefulWidthHasNoLimit(int? width)
    {
        var console = new FakeConsole { WindowWidth = width };

        Assert.Null(TerminalSettings.For(console.Out, console).Width);
    }

    [Fact]
    public void AConsoleThatRefusesEscapesKeepsItsWidth()
    {
        var console = new FakeConsole { AcceptsEscapes = false };
        var settings = TerminalSettings.For(console.Out, console);

        Assert.Equal((79, false), (settings.Width, settings.UsesEscapes));
    }

    // The console of the machine that runs the tests can be anything, but this output is never it.
    [Fact]
    public void AWriterInMemoryIsNeverATerminal()
    {
        using var output = new StringWriter();
        using var page = new ConsoleContentWriter(output);

        Assert.Equal(new TerminalSettings { Encoding = output.Encoding }, page.Terminal);
        Assert.Throws<ArgumentNullException>("output", () => TerminalSettings.For(null!));
    }

    [Fact]
    public void AWidthIsAtLeastOne()
    {
        Assert.Equal(1, new TerminalSettings { Width = 1 }.Width);
        Assert.Throws<ArgumentOutOfRangeException>("value", () => new TerminalSettings { Width = 0 });
    }

    private sealed class FakeConsole : IConsole
    {
        public TextWriter Out { get; init; } = new StreamWriter(Stream.Null, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));

        public bool IsOutputRedirected { get; init; }

        public Encoding OutputEncoding => Encoding.UTF8;

        public int? WindowWidth { get; init; } = 80;

        public bool AcceptsEscapes { get; init; } = true;

        /// <summary>How many times the settings asked the console to change.</summary>
        public int Asked { get; private set; }

        public bool TryUseEscapes()
        {
            Asked++;
            return AcceptsEscapes;
        }
    }
}
