// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;

namespace Axiotypic.Causal;

public sealed class DagittyTests
{
    [Fact]
    public void ADocumentKeepsVariablePropertiesAndNotesDiscardedDrawingInstructions()
    {
        var document = DagittyParseTests.ReadEveryWay("dag {\r\n bb=\"0,0,4,3\"\n X [e,pos=\"-.5,2\"] Y [o] U [latent] Z [adjusted]\r"
            + " U -> {X Y}\n X -> Y [pos=\"3,4\"] }");
        var graph = document.Graph;
        Assert.Equal(["X", "Y", "U", "Z"], graph.Variables.Select(v => v.Id));
        Assert.Same(graph.Variables[0], Assert.Single(document.Treatments));
        Assert.Same(graph.Variables[1], Assert.Single(document.Outcomes));
        Assert.Same(graph.Variables[3], Assert.Single(document.Adjusted));
        Assert.Equal((-0.5, 2.0), document.Positions[graph.Variables[0]]);
        Assert.Equal([(2, 2), (5, 10)], document.Notes.Select(note => (note.Line, note.Column)));
        Assert.Equal("dag {\nX [exposure,pos=\"-.5,2\"]\nY [outcome]\nU [latent]\nZ [adjusted]\nX -> Y\nU -> X\nU -> Y\n}\n",
            document.Write());
        Assert.Empty(Dagitty.Read(document.Write()).Notes);
        Assert.Equal("dag {\nX\nY\nU [latent]\nZ\nX -> Y\nU -> X\nU -> Y\n}\n", Dagitty.Write(graph));
    }

    [Fact]
    public void PropertiesDeclaredSeparatelyShareOneBracketAndKeepTheLastPosition()
    {
        var document = DagittyParseTests.ReadEveryWay(
            "dag { X [pos=\"1,2\"] Y X [e] X [adjusted] X [latent] X [o,pos=\"-.5, 3.00\"] }");
        const string Expected = "dag {\nX [latent,exposure,outcome,adjusted,pos=\"-.5, 3.00\"]\nY\n}\n";
        Assert.Equal(Expected, document.Write());
        Assert.Equal(Expected, Dagitty.Read(Expected).Write());
    }

    [Fact]
    public void APositionUsesADecimalPointAndNeverTurnsIntoAnExponent()
    {
        const string Text = "dag {\nX [pos=\"0.00000001,-1.2\"]\n}\n";
        var document = Dagitty.Read(Text);
        Assert.Equal((1e-8, -1.2), Assert.Single(document.Positions).Value);
        Assert.Equal(Text, document.Write());
    }

    [Theory]
    [InlineData(";dag { X -> Y }", 1, 1)]
    [InlineData("dag ;{ X -> Y }", 1, 5)]
    [InlineData("dag { X -> Y };", 1, 15)]
    [InlineData("dag { X -> Y }\r\n ;", 2, 2)]
    [InlineData("dag { X -> {} [pos=\"1,2\"] }", 1, 16)]
    [InlineData("dag { {} -> X [pos=\"1,2\"] }", 1, 16)]
    [InlineData("dag { A -> B; X -> {} [pos=\"1,2\"] }", 1, 24)]
    [InlineData("dag { {} -> {X -> Y} [pos=\"1,2\"] }", 1, 23)]
    [InlineData("dag { A -> }", 1, 12)]
    [InlineData("dag { A -> {B -> } }", 1, 18)]
    [InlineData("dag { A -> B C -> A\n B -> C }", 2, 4)]
    [InlineData("dag { {A B} -> {X Y}\r\n\tX <- A }", 2, 4)]
    [InlineData("dag { A -> {B -> C}\n A -> C }", 2, 4)]
    [InlineData("dag { {A B} [latent] }", 1, 13)]
    [InlineData("dag { A [exposure] -> B }", 1, 20)]
    [InlineData("dag { X [l] }", 1, 10)]
    [InlineData("dag { X [e,,o] }", 1, 12)]
    [InlineData("dag { X [pos=\"1e3,2\"] }", 1, 14)]
    [InlineData("dag { X [pos=\"1,2,3\"] }", 1, 14)]
    [InlineData("dag { X [pos=\"NaN,2\"] }", 1, 14)]
    [InlineData("dag { X [pos=\"1,Infinity\"] }", 1, 14)]
    [InlineData("dag { X [pos=1] }", 1, 14)]
    [InlineData("dag { bb=\"1,2\" }", 1, 10)]
    [InlineData("dag { label=\"treatment\" }", 1, 7)]
    [InlineData("dag { \"a\nb\" }", 1, 9)]
    [InlineData("dag { \"a\tb\" }", 1, 9)]
    [InlineData("dag { \"  \" }", 1, 7)]
    [InlineData("dag { \"🙂\" -- Y }", 1, 12)]
    [InlineData("dag { X\u00a0Y }", 1, 8)]
    [InlineData("dag { X @-> Y }", 1, 9)]
    [InlineData("dag { X <-@ Y }", 1, 9)]
    [InlineData("dag { X } dag {}", 1, 11)]
    public void InvalidTextPointsToTheFault(string text, int line, int column)
    {
        var fault = DagittyParseTests.FailEveryWay(text);
        Assert.Equal((line, column), (fault.Line, fault.Column));
    }

    [Fact]
    public void AnArrowPositionCanReferToAnEarlierArrowInTheSameChain()
    {
        var empty = Dagitty.Read(" \tdag \n{ X -> {}; }\r\n");
        Assert.Equal("dag {\nX\n}\n", empty.Write());
        Assert.Empty(empty.Notes);

        var chain = Dagitty.Read("dag { X -> Y -> {} [pos=\"1,2\"] }");
        Assert.Equal("dag {\nX\nY\nX -> Y\n}\n", chain.Write());
        var note = Assert.Single(chain.Notes);
        Assert.Equal((1, 21), (note.Line, note.Column));
    }

    [Fact]
    public void EveryPrefixOfAValidBlockEitherParsesOrReportsTheLocation()
    {
        const string Text = """
            dag {
              bb="0,0,4,5"
              "a\"b 🙂" [e, pos="-.2,0"]
              "a\"b 🙂" <- {z [adjusted] {U [latent] W}} -> {Y [o] B} -> C [pos="2,1"];
            }
            """;
        var complete = Text.LastIndexOf('}', StringComparison.Ordinal);
        for (var i = 0; i <= Text.Length; i++)
        {
            var prefix = Text[..i];
            if (i <= complete)
            {
                var fault = DagittyParseTests.FailEveryWay(prefix);
                Assert.True(fault.Line > 0 && fault.Column > 0);
            }
            else
            {
                Assert.Equal(7, DagittyParseTests.ReadEveryWay(prefix).Graph.Variables.Count);
            }
        }
    }

    [Fact]
    public async Task OversizedInputsFailWithinTheTimeLimit()
    {
        var token = TestContext.Current.CancellationToken;
        var inputs = new[]
        {
            ("dag {}" + new string(' ', 999_995), "1,000,000"),
            ("dag {" + new string('{', 100_000) + "X" + new string('}', 100_000) + "}", "64"),
            ("dag {" + Names(10_001) + "}", "10,000"),
            ("dag { {" + Names(5_000) + "} -> {" + Names(5_000, 5_000) + "} }", "100,000"),
            ("dag { A -> B {" + Names(250) + "} -> {" + Names(400, 250) + "} }", "100,000"),
        };
        foreach (var (text, limit) in inputs)
        {
            var fault = await Task.Run(() => DagittyParseTests.FailEveryWay(text), token)
                .WaitAsync(TimeSpan.FromSeconds(5), token).ConfigureAwait(true);
            Assert.Contains(limit, fault.Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void EachLimitIsInclusive()
    {
        Assert.Empty(DagittyParseTests.ReadEveryWay("dag {}" + new string(' ', 999_994)).Graph.Variables);
        Assert.Single(DagittyParseTests.ReadEveryWay("dag {" + new string('{', 64) + "X" + new string('}', 64) + "}").Graph.Variables);
        Assert.Equal(10_000, DagittyParseTests.ReadEveryWay("dag {" + Names(10_000) + "}").Graph.Variables.Count);
        var graph = DagittyParseTests.ReadEveryWay("dag { {" + Names(250) + "} -> {" + Names(400, 250) + "} }").Graph;
        Assert.Equal(100_000, graph.Variables.Sum(v => graph.Children(v).Count));
    }

    [Fact]
    public void TheWriterRejectsGraphsBeyondTheReaderLimits()
    {
        var manyVariables = new DagBuilder();
        for (var i = 0; i <= 10_000; i++)
        {
            manyVariables.AddObservedVariable(i.ToString(CultureInfo.InvariantCulture));
        }

        var variables = manyVariables.Build();
        Assert.Throws<ArgumentException>("graph", () => Dagitty.Write(variables));

        var manyArrows = new DagBuilder();
        var nodes = Enumerable.Range(0, 651).Select(i => manyArrows.AddObservedVariable(i.ToString(CultureInfo.InvariantCulture))).ToArray();
        for (var i = 0; i < 250; i++)
        {
            for (var j = 250; j < 650; j++)
            {
                manyArrows.AddArrow(nodes[i], nodes[j]);
            }
        }

        manyArrows.AddArrow(nodes[0], nodes[650]);
        var arrows = manyArrows.Build();
        Assert.Throws<ArgumentException>("graph", () => Dagitty.Write(arrows));
    }

    [Fact]
    public void ExpandingAGroupCannotWriteUnboundedCopiesOfALongName()
    {
        var document = Dagitty.Read("dag {" + new string('x', 200_000) + " -> {" + Names(1000) + "} }");
        Assert.Throws<InvalidOperationException>(document.Write);
    }

    [Fact]
    public void TheWriterRefusesIdsThatDagittyCannotRepresent()
    {
        string[] ids = ["a\nb", "a\rb", "a\0b", "\tX", "a\u007f", "a\u2028b", "a\u2029b", "a\uD800", "\uDC00b",
            "abc\\", "graph", "node", "constructor", "__proto__", "toString"];
        foreach (var id in ids)
        {
            var builder = new DagBuilder();
            builder.AddObservedVariable(id);
            var graph = builder.Build();
            Assert.Throws<ArgumentException>("graph", () => Dagitty.Write(graph));
        }
    }

    [Fact]
    public void DroppingMeasurementTimesRequiresConsent()
    {
        var builder = new DagBuilder();
        builder.AddLatentVariable("U", 0);
        var graph = builder.Build();
        Assert.Throws<ArgumentException>("graph", () => Dagitty.Write(graph));
        Assert.Equal("dag {\nU [latent]\n}\n", Dagitty.Write(graph, omitTimes: true));
        Assert.Equal(0, graph.Variables[0].Time);
    }

    [Fact]
    public void NullArgumentsNameTheCallersParameter()
    {
        Assert.Throws<ArgumentNullException>("text", () => Dagitty.Read(null!));
        Assert.Throws<ArgumentNullException>("graph", () => Dagitty.Write(null!));
    }

    private static string Names(int count, int start = 0) =>
        string.Join(' ', Enumerable.Range(start, count).Select(i => i.ToString(CultureInfo.InvariantCulture)));
}
