// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using static StudyDesigner.Core.Causal.CausalExamples;

namespace StudyDesigner.Core.Causal;

public class CausalInputsTests
{
    [Fact]
    public void Example_IsComplete() => Assert.Empty(Tutored.GetProblems());

    [Theory]
    [InlineData(19, 80, nameof(CausalInputs.People))]
    [InlineData(20, 80, null)]
    [InlineData(150.5, 80, nameof(CausalInputs.People))]
    [InlineData(double.NaN, 80, nameof(CausalInputs.People))]
    [InlineData(100_001, 80, nameof(CausalInputs.People))]
    [InlineData(150, 2.5, nameof(CausalInputs.TargetPercent))]
    [InlineData(150, 99.9, null)]
    [InlineData(150, 100, nameof(CausalInputs.TargetPercent))]
    [InlineData(150, double.NaN, nameof(CausalInputs.TargetPercent))]
    public void Problems_NameTheField(double people, double target, string? field) => Assert.Equal(
        field is null ? [] : [field],
        (Tutored with { People = people, TargetPercent = target }).GetProblems().Select(problem => problem.Field));

    [Fact]
    public void Question_NeedsMeasuredVariables()
    {
        Assert.Equal("Choose the cause.", Assert.Single((Tutored with { Cause = null }).GetProblems()).Message);
        Assert.Equal("The study has to measure this variable.",
            Assert.Single(Tutored.WithGraph(Tutored.Graph.SetMeasured(Score, false)).GetProblems()).Message);
    }

    [Fact]
    public void Graph_TakesItsVariablesOutOfTheQuestion()
    {
        Assert.Null(Tutored.WithGraph(Tutored.Graph.Remove(Tutoring)).Cause);
        Assert.Null(Tutored.WithGraph(Tutored.Graph.Remove(Score)).Outcome);
        Assert.Equal([ExamVersion], Tutored.WithGraph(Tutored.Graph.Remove(Grade)).Adjusted);
        Assert.Equal([ExamVersion], Tutored.WithGraph(Tutored.Graph.SetMeasured(Grade, false)).Adjusted);
    }

    [Fact]
    public void CauseAndOutcome_ChangePlaces()
    {
        var turned = Tutored.WithCause(Score);
        Assert.Equal((Score, Tutoring), (turned.Cause, turned.Outcome));

        turned = Tutored.WithOutcome(Tutoring);
        Assert.Equal((Score, Tutoring), (turned.Cause, turned.Outcome));

        // The analysis cannot adjust for the cause itself.
        var other = Tutored.WithCause(Grade);
        Assert.Equal((Grade, Score), (other.Cause, other.Outcome));
        Assert.Equal([ExamVersion], other.Adjusted);
    }

    // If the outcome were a choice for an open cause, it would move there and leave the outcome open.
    [Fact]
    public void Choices_LeaveOutTheOtherEndOfAnOpenQuestion()
    {
        var measured = Unmeasured.Graph.Variables.Where(variable => variable.IsMeasured).Select(variable => variable.Id).ToList();
        var (noCause, noOutcome) = (Unmeasured with { Cause = null }, Unmeasured with { Outcome = null });

        Assert.Equal(measured.Where(id => id != Score), noCause.CauseChoices.Select(variable => variable.Id));
        Assert.Equal(measured, noCause.OutcomeChoices.Select(variable => variable.Id));
        Assert.Equal(measured.Where(id => id != Tutoring), noOutcome.OutcomeChoices.Select(variable => variable.Id));
        Assert.Equal(measured, noOutcome.CauseChoices.Select(variable => variable.Id));

        // With both ends, a person can still turn the question around.
        Assert.Equal(measured, Unmeasured.CauseChoices.Select(variable => variable.Id));
        Assert.Equal(measured, Unmeasured.OutcomeChoices.Select(variable => variable.Id));

        // A cause that nobody measures any more stays in its own list.
        var unmeasured = Unmeasured.WithGraph(Unmeasured.Graph.SetMeasured(Tutoring, false));
        Assert.Contains(unmeasured.CauseChoices, variable => variable.Id == Tutoring);
        Assert.DoesNotContain(unmeasured.OutcomeChoices, variable => variable.Id == Tutoring);
    }

    [Fact]
    public void Adjusted_CannotHaveTheQuestionOrAnUnmeasuredVariable()
    {
        Assert.Equal([Grade, ExamVersion, Distance], Tutored.WithAdjusted(Distance, true).Adjusted);
        Assert.Equal([ExamVersion], Tutored.WithAdjusted(Grade, false).Adjusted);
        Assert.Throws<ArgumentException>("id", () => Tutored.WithAdjusted(Tutoring, true));
        Assert.Throws<ArgumentException>("id", () => Tutored.WithAdjusted(Score, true));
        Assert.Throws<ArgumentException>("id", () => Unmeasured.WithAdjusted(Motivation, true));
    }
}
