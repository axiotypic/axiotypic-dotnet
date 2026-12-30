// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;

namespace Axiotypic.Statistics.Bayesian;

public sealed class OrderedAnswersTests
{
    [Fact]
    public void AnswersKeepTheOrderOfTheLabels()
    {
        // Alphabetical order would put never first, often second and sometimes third.
        string[] labels = ["never", "sometimes", "often"];
        string[] rows = ["often", "never", "sometimes", "often"];
        var answers = new OrderedAnswers(labels, rows);
        labels[0] = "edited";
        rows[0] = "edited";
        Assert.Equal(["never", "sometimes", "often"], answers.Labels);
        Assert.Equal([2, 0, 1, 2], answers.Positions.ToArray());
        Assert.Equal(4, answers.Count);
    }

    // Nobody gave the highest answer. The labels still say that it exists.
    [Fact]
    public void AnAnswerThatNobodyGaveKeepsItsPlace() =>
        Assert.Equal([1, 0], new OrderedAnswers(["low", "middle", "high"], ["middle", "low"]).Positions.ToArray());

    [Theory]
    [InlineData("Often", "The answer 'Often' at row 1 is not one of the labels.")]
    [InlineData("often ", "The answer 'often ' at row 1 is not one of the labels.")]
    [InlineData("", "The answer '' at row 1 is not one of the labels.")]
    [InlineData(null, "The answer at row 1 is missing.")]
    public void AnUnknownAnswerIsAnError(string? answer, string message)
    {
        var error = Assert.Throws<ArgumentException>("answers", () =>
            new OrderedAnswers(["never", "sometimes", "often"], ["never", answer!, "sometimes"]));
        Assert.StartsWith(message, error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void LabelsMustBeAtLeastTwoDifferentTexts()
    {
        Assert.Throws<ArgumentNullException>("labels", () => new OrderedAnswers(null!, ["a"]));
        foreach (var labels in (string[][])[[], ["a"], ["a", "b", "a"], ["a", " "], ["a", null!]])
        {
            Assert.Throws<ArgumentException>("labels", () => new OrderedAnswers(labels, ["a"]));
        }

        Assert.Throws<ArgumentException>("answers", () => new OrderedAnswers(["a", "b"], []));
    }

    // A column of a table that already has an order gives both arguments.
    [Fact]
    public void AColumnWithAnOrderGivesTheLabelsAndTheRows()
    {
        var column = Series.Create(["often", "never", "often"], name: "tired");
        var answers = new OrderedAnswers(["never", "sometimes", "often"], [.. column.Select(value => value!)]);
        Assert.Equal([2, 0, 2], answers.Positions.ToArray());
    }
}
