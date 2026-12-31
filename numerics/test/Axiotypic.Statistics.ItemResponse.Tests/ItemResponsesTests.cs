// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;

namespace Axiotypic.Statistics.ItemResponse;

public sealed class ItemResponsesTests
{
    [Fact]
    public void AnswersAreGroupedByPersonInTheOrderOfTheirRows()
    {
        var responses = Create(["Zoe", "Adam", "Zoe", "Adam"], ["milk", "dog", "ball", "milk"], [0, 1, 1, 0]);

        var frame = responses.ToDataFrame();

        Assert.Equal(["Zoe", "Adam"], responses.People);
        Assert.Equal(["milk", "dog", "ball"], responses.Items);
        Assert.Equal(4, responses.Count);
        Assert.Null(responses.TrueAbilities);
        Assert.Equal(["person", "item", "answer"], frame.Select(column => column.Name));
        Assert.Equal(["Zoe", "Zoe", "Adam", "Adam"], frame.Column<string>("person"));
        Assert.Equal(["milk", "ball", "dog", "milk"], frame.Column<string>("item"));
        Assert.Equal([0, 1, 1, 0], frame.Column<int>("answer"));
    }

    [Fact]
    public void ATableWithoutRowsHasNoPeople()
    {
        var responses = Create([], [], []);

        var scores = ItemBank.FromDifficulty(["ball"], [1], [0])
            .Score(responses, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Empty(responses.People);
        Assert.Equal(0, responses.ToDataFrame().RowCount);
        Assert.Empty(scores);
        Assert.Equal(0, scores.ToDataFrame().RowCount);
        Assert.NotEmpty(scores.ToString());
    }

    [Fact]
    public void NamesThatDifferInCaseAreDifferent()
    {
        var responses = Create(["Zoe", "zoe"], ["dog", "dog"], [0, 1]);

        Assert.Equal(["Zoe", "zoe"], responses.People);
    }

    [Fact]
    public void TwoAnswersToOneItemAreAnError()
    {
        var error = Assert.Throws<ArgumentException>("item",
            () => Create(["Zoe", "Adam", "Zoe"], ["dog", "dog", "dog"], [1, 1, 1]));

        Assert.StartsWith("Person Zoe has two answers to the item dog, at rows 0 and 2.", error.Message,
            StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(2)]
    [InlineData(-1)]
    public void AnAnswerMustBeZeroOrOne(int answer)
    {
        var error = Assert.Throws<ArgumentException>(nameof(answer), () => Create(["Zoe", "Adam"], ["dog", "dog"], [1, answer]));

        Assert.StartsWith($"The answer at row 1 is {answer}.", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ColumnsMustFitTogether()
    {
        Assert.Throws<ArgumentException>("item", () => Create(["Zoe"], ["dog", "ball"], [1]));
        Assert.Throws<ArgumentException>("answer", () => Create(["Zoe"], ["dog"], []));
        Assert.Throws<ArgumentException>("person", () => Create([""], ["dog"], [1]));
        Assert.Throws<ArgumentException>("person", () => Create([null!], ["dog"], [1]));
        Assert.Throws<ArgumentException>("item", () => Create(["Zoe"], [""], [1]));
        var names = Series.Create(["Zoe"]);
        var answers = Series.Create([1]);
        Assert.Throws<ArgumentNullException>("person", () => ItemResponses.Create(null!, names, answers));
        Assert.Throws<ArgumentNullException>("item", () => ItemResponses.Create(names, null!, answers));
        Assert.Throws<ArgumentNullException>("answer", () => ItemResponses.Create(names, names, null!));
    }

    private static ItemResponses Create(string[] person, string[] item, int[] answer) =>
        ItemResponses.Create(Series.Create(person), Series.Create(item), Series.Create(answer));
}
