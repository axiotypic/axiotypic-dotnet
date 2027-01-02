// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.ExceptionServices;

namespace Axiotypic.Causal;

public sealed class DagittyParseTests
{
    [Fact]
    public void NullTextIsInvalidAndOnlyTheThrowingFormsRefuseIt()
    {
        Assert.Throws<ArgumentNullException>("text", () => Dagitty.Parse(null!));
        Assert.False(Dagitty.TryParse(null, out var document));
        Assert.Null(document);
        Assert.False(Dagitty.TryParseWithFault(null, out document, out var fault));
        Assert.Null(document);
        Assert.Equal((1, 1, "The text is null."), (fault.Line, fault.Column, fault.Reason));
    }

    [Theory]
    [InlineData("", 1, 1, "Expected a dag block.")]
    [InlineData("dag { X -> }", 1, 12, "Expected a variable or group after the arrow.")]
    [InlineData("dag {\r\n\tX <-> Y }", 2, 4, "Only directed arrows are supported.")]
    [InlineData("dag { \"🙂\" -- Y }", 1, 12, "Only directed arrows are supported.")]
    [InlineData("dag { X -> Y\r Y -> X }", 2, 4, "The graph contains a directed cycle.")]
    [InlineData("dag { X -> Y\n Y <- X }", 2, 4, "The graph repeats an arrow.")]
    [InlineData("dag { X -> X }", 1, 9, "A variable cannot point to itself.")]
    [InlineData("dag { X [pos=\"1\"] }", 1, 14, "Expected 2 decimal coordinates separated by commas.")]
    [InlineData("dag { X [weight=\"1\"] }", 1, 10, "Unsupported variable property.")]
    [InlineData("dag { \"X", 1, 9, "Expected '\"'.")]
    public void AFaultGivesItsLocationAndReasonSeparately(string text, int line, int column, string reason)
    {
        Assert.False(Dagitty.TryParseWithFault(text, out var document, out var fault));
        Assert.Null(document);
        Assert.Equal((line, column, reason), (fault.Line, fault.Column, fault.Reason));
        var error = Assert.Throws<DagittyFormatException>(() => Dagitty.Parse(text));
        Assert.Equal((line, column), (error.Line, error.Column));
        Assert.Equal($"Line {line}, column {column}. {reason}", error.Message);
    }

    [Fact]
    public void TryingInvalidTextThrowsNothingInternally()
    {
        string[] texts = ["", "dag {", "dag { X -> }", "dag { X <-> Y }", "dag { X -> Y Y -> X }", "dag { X -> Y X -> Y }",
            "dag { X [pos=\"1\"] }", "dag { X [weight=\"1\"] }", "dag { \"X", "dag {} dag {}", "dag {" + new string('{', 65)];
        var thread = Environment.CurrentManagedThreadId;
        var thrown = 0;
        void Count(object? sender, FirstChanceExceptionEventArgs e)
        {
            // Other tests can throw on their own threads at the same time.
            if (Environment.CurrentManagedThreadId == thread)
            {
                thrown++;
            }
        }

        AppDomain.CurrentDomain.FirstChanceException += Count;
        try
        {
            foreach (var text in texts)
            {
                Assert.False(Dagitty.TryParse(text, out _));
                Assert.False(Dagitty.TryParseWithFault(text, out _, out _));
            }

            Assert.Equal(0, thrown);
            Assert.Throws<DagittyFormatException>(() => Dagitty.Parse(texts[0]));
            Assert.NotEqual(0, thrown);
        }
        finally
        {
            AppDomain.CurrentDomain.FirstChanceException -= Count;
        }
    }

    // Reads valid text in every way and checks that each result equals the one from Read. Returns the one from TryParse.
    internal static Dagitty ReadEveryWay(string text)
    {
        var expected = Dagitty.Read(text);
        Same(expected, Dagitty.Parse(text));
        Assert.True(Dagitty.TryParseWithFault(text, out var document, out var fault));
        Assert.Null(fault);
        Same(expected, document);
        Assert.True(Dagitty.TryParse(text, out document));
        Same(expected, document);
        return document;
    }

    // Reads invalid text in every way and checks that each fault equals the one from Read.
    internal static DagittyFormatException FailEveryWay(string text)
    {
        var expected = Assert.Throws<DagittyFormatException>(() => Dagitty.Read(text));
        var error = Assert.Throws<DagittyFormatException>(() => Dagitty.Parse(text));
        Assert.Equal((expected.Line, expected.Column, expected.Message), (error.Line, error.Column, error.Message));
        Assert.False(Dagitty.TryParse(text, out var document));
        Assert.Null(document);
        Assert.False(Dagitty.TryParseWithFault(text, out document, out var fault));
        Assert.Null(document);
        Assert.Equal((expected.Line, expected.Column), (fault.Line, fault.Column));
        Assert.Equal(expected.Message, $"Line {fault.Line}, column {fault.Column}. {fault.Reason}");
        return expected;
    }

    private static void Same(Dagitty expected, Dagitty actual)
    {
        Assert.NotSame(expected, actual);
        Assert.Equal(Variables(expected), Variables(actual));
        Assert.Equal(Arrows(expected), Arrows(actual));
        Assert.Equal(Ids(expected.Treatments), Ids(actual.Treatments));
        Assert.Equal(Ids(expected.Outcomes), Ids(actual.Outcomes));
        Assert.Equal(Ids(expected.Adjusted), Ids(actual.Adjusted));
        Assert.Equal(Places(expected), Places(actual));
        Assert.Equal(expected.Notes.Select(n => (n.Line, n.Column, n.Message)), actual.Notes.Select(n => (n.Line, n.Column, n.Message)));

        static IEnumerable<string> Variables(Dagitty document) => document.Graph.Variables.Select(v =>
            $"{v.Id} {v.IsLatent} <- {string.Join(',', document.Graph.Parents(v).Select(p => p.Index))}");

        static IEnumerable<string> Ids(IEnumerable<DagVariable> variables) => variables.Select(v => v.Id);

        static IEnumerable<(int, int)> Arrows(Dagitty document) =>
            document.Graph.Arrows.Select(arrow => (arrow.From.Index, arrow.To.Index));

        static IEnumerable<(string, (double, double))> Places(Dagitty document) => document.Graph.Variables
            .Where(document.Positions.ContainsKey).Select(v => (v.Id, document.Positions[v]));
    }
}
