// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using static StudyDesigner.Core.Causal.CausalExamples;

#pragma warning disable CA5394 // The test graphs need a repeatable sequence, not a secure one.

namespace StudyDesigner.Core.Causal;

public class CausalAnalystTests
{
    // The expected values come from NumPy, which solves the regression from the covariance of all variables, and SciPy 1.18.1,
    // which integrates the power of the noncentral t distribution over the spread of the cause.
    [Theory]
    [InlineData(new[] { Grade, ExamVersion }, 0.2, 0.7969435661444589, 0.8511812558921847, 132)]
    [InlineData(new[] { Grade, ExamVersion, Distance }, 0.2, 0.8857532520569212, 0.7692538872503307, 162)]
    [InlineData(new[] { Grade }, 0.2, 0.9360504666899516, 0.7294464307485915, 178)]
    [InlineData(new[] { Grade, Distance }, 0.2, 1.0403619279733716, 0.6362177360042688, 219)]
    [InlineData(new int[0], 0.36, 0.932952303175248, 0.9955818008848838, null)]
    [InlineData(new[] { Grade, ExamVersion, Practice }, 0.12, 0.8308658707866723, 0.4097439086867787, null)]
    [InlineData(new[] { Grade, ExamVersion, Reply }, 0.12826578188903345, 0.8234608902252759, 0.4629576947928419, null)]
    [InlineData(new[] { ExamVersion, Distance, Practice, Reply }, 0.21903539196956323, 0.9591786106302447, 0.7754925362474092, null)]
    public void Choice_MatchesTheReference(int[] adjusted, double finds, double spread, double power, int? people)
    {
        var analysis = Analyze(Tutored with { Adjusted = [.. adjusted] });

        Assert.Equal(0.2, analysis.Effect, 1e-12);
        Assert.Equal(finds, analysis.Current.Finds, 1e-12);
        Assert.Equal(spread, analysis.Current.Spread, 1e-12);
        Assert.Equal(power, analysis.Current.Power, 1e-9);
        Assert.Equal(people, analysis.Current.PeopleNeeded);
        Assert.Equal(people is not null, analysis.Current.IsValid);
    }

    [Fact]
    public void Choices_AreAllCompared_WithTheCheapestFirst()
    {
        var analysis = Analyze(Tutored);

        Assert.True(analysis.HasAllChoices);
        Assert.Equal(32, analysis.Choices.Length);
        Assert.Equal(["0 1", "0 1 2", "0", "0 2"],
            analysis.Choices.Where(choice => choice.IsValid).Select(choice => string.Join(' ', choice.Adjusted)));
        Assert.Same(analysis.Choices[0], analysis.Best);
        Assert.Empty(analysis.Remedies);
        Assert.Null(analysis.MainFault);
    }

    // A regression finds the true effect exactly when the choice is valid. The effects are random, so that no bias is zero by
    // chance. This compares the rules for arrows with arithmetic that knows nothing about them.
    [Fact]
    public void ValidChoices_AreTheOnesWithoutBias()
    {
        var random = new Random(20261231);
        var (valid, biased) = (0, 0);
        for (var graphs = 0; graphs < 60; graphs++)
        {
            var arrows = (from cause in Enumerable.Range(0, 7)
                          from effect in Enumerable.Range(cause + 1, 6 - cause)
                          where random.NextDouble() < 0.4
                          select new GraphArrow(cause, effect, (0.15 + (0.25 * random.NextDouble())) * (random.Next(2) == 0 ? -1 : 1)))
                .ToList();
            var graph = CausalGraph.Create(
                Enumerable.Range(0, 7).Select(id => new GraphVariable(id, "V" + id, id is 2 or 4 || random.Next(4) > 0, 0, 0)),
                arrows);
            var analysis = Analyze(new() { Graph = graph, Cause = 2, Outcome = 4 });
            if (analysis.Impossible is not null)
            {
                continue;
            }

            foreach (var choice in analysis.Choices)
            {
                Assert.True(choice.IsValid == double.Abs(choice.Finds - analysis.Effect) < 1e-9,
                    $"Graph {graphs} with {string.Join(", ", choice.Adjusted)}: finds {choice.Finds}, effect {analysis.Effect}.");
                _ = choice.IsValid ? valid++ : biased++;
            }

            Assert.Equal(analysis.HasAnswer, analysis.Choices.Any(choice => choice.IsValid));
        }

        Assert.True(valid > 100 && biased > 100, $"{valid} valid and {biased} biased choices are too few to compare.");
    }

    [Fact]
    public void UnmeasuredCause_LeavesNoAnswer_AndTwoWaysOut()
    {
        var analysis = Analyze(Unmeasured);

        Assert.False(analysis.HasAnswer);
        Assert.Null(analysis.Best);
        Assert.Equal((ChoiceFaultKind.CommonCause, Motivation, null),
            (analysis.Obstacle!.Kind, analysis.Obstacle.Variable, analysis.Obstacle.Fix));
        Assert.Equal(0.30714285714285716, analysis.Current.Finds, 1e-12);
        Assert.Collection(analysis.Remedies,
            measure =>
            {
                Assert.Equal((Motivation, false), (measure.Measured, measure.IsRandom));
                Assert.Equal([Grade, ExamVersion, Motivation], measure.Choice.Adjusted);
                Assert.Equal(0.8976741015055, measure.Choice.Power, 1e-9);
                Assert.Equal(115, measure.Choice.PeopleNeeded);
            },
            randomize =>
            {
                Assert.Equal((null, true), (randomize.Measured, randomize.IsRandom));
                Assert.Equal([Grade, ExamVersion], randomize.Choice.Adjusted);

                // NumPy and SciPy, and 40,000 simulated studies: 0.9229 with a standard error of 0.0013.
                Assert.Equal(0.9224321634240, randomize.Choice.Power, 1e-9);
                Assert.Equal(105, randomize.Choice.PeopleNeeded);
            });
    }

    // Prior grade raises tutoring. If it also raises the score, the scores spread less without the first of these, and more if it
    // lowers the score. The numbers are from NumPy and SciPy. In 40,000 simulated studies each, the power was 0.8248 and 0.7567,
    // with standard errors of 0.0019 and 0.0021.
    [Theory]
    [InlineData(0.4, 0.8224288567683, 142, 0.4134, 0.4651, 0.124, 0.2067)]
    [InlineData(-0.4, 0.7561985276757, 167, -0.3878, 0.4363, 0.1163, 0.1939)]
    public void RandomStudy_KeepsWhatChanceAddsToEachVariable(
        double effect, double power, int people, double grade, double version, double tutoring, double practice)
    {
        var graph = Tutored.Graph.SetMeasured(Grade, false).SetEffect(Grade, Score, effect);
        var random = Analyze(Tutored.WithGraph(graph)).Remedies.Single(remedy => remedy.IsRandom);
        var after = random.Inputs.Graph;

        Assert.Equal(power, random.Choice.Power, 1e-9);
        Assert.Equal(people, random.Choice.PeopleNeeded);
        Assert.Equal([grade, version, tutoring, practice],
            new[] { Grade, ExamVersion, Tutoring, Practice }.Select(cause => double.Round(after.Find(cause, Score)!.Effect, 4)));
        Assert.DoesNotContain(after.Arrows, arrow => arrow.To == Tutoring);
    }

    // Each change of the study has to do what the page says about it.
    [Fact]
    public void Remedies_MakeTheQuestionAnswerable()
    {
        foreach (var remedy in Analyze(Unmeasured).Remedies)
        {
            var after = Analyze(remedy.Inputs);

            Assert.True(after.Current.IsValid);
            Assert.Equal(remedy.Choice.Power, after.Current.Power, 1e-12);
            Assert.Equal(after.Best!.Adjusted, after.Current.Adjusted);
        }
    }

    // B affects only the outcome, so the smallest valid sets leave it out, but it saves people. The page compares every choice after
    // the change, so the remedy has to do that too. The sizes come from NumPy and SciPy. Without B, they would be 198 and 184.
    [Fact]
    public void Remedy_PromisesTheBestChoiceAfterTheChange()
    {
        var inputs = WithEffects(Ask("U*>T, U*>Y, T>Y, B>Y, X>T, Z*>Y"), 0.4, 0.3, 0.2, 0.7, 0.8, 0.2);
        var remedies = Analyze(inputs).Remedies;

        Assert.Equal([("U B", 85), ("B", 89)], remedies.Select(remedy => (
            string.Join(' ', remedy.Choice.Adjusted.Select(id => inputs.Graph[id].Name)), remedy.Choice.PeopleNeeded!.Value)));
        Assert.All(remedies, remedy => Assert.Equal(remedy.Choice.PeopleNeeded, Analyze(remedy.Inputs).Best!.PeopleNeeded));
    }

    // At random, T and U are independent. They then explain 0.99 and 0.7 squared, and chance adds less than a thousandth of the whole,
    // so the page has no numbers for that study. To measure U changes nothing about the data.
    [Fact]
    public void Remedy_IsNotOfferedWithoutNumbers()
    {
        var analysis = Analyze(WithEffects(Ask("U*>T, U*>Y, T>Y"), 0.34, -0.7, 0.99));

        Assert.Null(analysis.Impossible);
        Assert.Equal([(false, 5)], analysis.Remedies.Select(remedy => (remedy.IsRandom, remedy.Choice.PeopleNeeded!.Value)));
        Assert.All(analysis.Remedies, remedy => Assert.Null(Analyze(remedy.Inputs).Impossible));
    }

    // The direct effect of -0.09 and the 0.3 times 0.3 through M cancel. They still do if chance decides T, although the variables
    // then have other standard deviations.
    [Fact]
    public void Remedy_KeepsEffectsThatCancel()
    {
        var analysis = Analyze(WithEffects(Ask("U*>T, U*>Y, U*>M, T>M, M>Y, T>Y"), 0.4, 0.4, 0.3, 0.3, 0.3, -0.09));
        var random = Analyze(analysis.Remedies.Single(remedy => remedy.IsRandom).Inputs);

        Assert.Equal(0, random.Effect, 1e-15);
        Assert.Null(random.Current.PeopleNeeded);
        Assert.Null(CausalPage.Create(random).CreateStudy(new()));
    }

    [Fact]
    public void TwoUnmeasuredCauses_NeedBothMeasured()
    {
        var analysis = Analyze(Ask("A*>T, A*>Y, B*>T, B*>Y, T>Y"));

        Assert.Equal([(null, false), (null, true)], analysis.Remedies.Select(remedy => (remedy.Measured, remedy.IsRandom)));
        Assert.All(analysis.Remedies[0].Inputs.Graph.Variables, variable => Assert.True(variable.IsMeasured));
    }

    [Theory]
    [InlineData("P>T, P>Y, T>Y", "", ChoiceFaultKind.CommonCause, "P", "", "P")]
    [InlineData("U*>P, P>T, U*>Y, T>Y", "", ChoiceFaultKind.CommonCause, "U", "", "P")]
    [InlineData("Y>T", "", ChoiceFaultKind.Reversed, "Y", "", null)]
    [InlineData("T>M, M>Y", "M", ChoiceFaultKind.Mediator, "M", "", "M")]
    [InlineData("T>Y, Y>R", "R", ChoiceFaultKind.Result, "R", "Y", "R")]
    [InlineData("T>Y, Y>R, T>R", "R", ChoiceFaultKind.Result, "R", "T Y", "R")]
    [InlineData("A>T, A>C, B>C, B>Y, T>Y", "C", ChoiceFaultKind.Collider, "C", "A B", "C")]
    [InlineData("T>M, M>Y, M>K", "K", ChoiceFaultKind.MediatorResult, "K", "M", "K")]
    public void Fault_SaysWhatIsWrong(
        string arrows, string adjusted, ChoiceFaultKind kind, string variable, string sources, string? fix)
    {
        var inputs = Ask(arrows, adjusted);
        var fault = Analyze(inputs).Current.Faults[0];

        Assert.Equal(kind, fault.Kind);
        Assert.Equal(variable, inputs.Graph[fault.Variable].Name);
        Assert.Equal(sources, string.Join(' ', fault.Sources.Select(id => inputs.Graph[id].Name)));
        Assert.Equal(fix, fault.Fix is { } id ? inputs.Graph[id].Name : null);
        Assert.NotEmpty(fault.Arrows);
        Assert.All(fault.Arrows, arrow => Assert.NotNull(inputs.Graph.Find(arrow.From, arrow.To)));
    }

    // The path from T to Y goes through the colliders C and D. The variable and its sources have to be those of one collider, whichever
    // order the graph lists them in.
    [Theory]
    [InlineData("A>T, A>C, B>C, B>D, E>D, E>Y, T>Y", "C D")]
    [InlineData("B>D, E>D, B>C, A>C, A>T, E>Y, T>Y", "C D")]
    [InlineData("F>G, B>D, E>D, D>F, B>C, A>C, A>T, E>Y, T>Y", "C G")]
    public void FaultWithTwoColliders_NamesTheSourcesOfTheVariable(string arrows, string adjusted)
    {
        var inputs = Ask(arrows, adjusted);
        var fault = Analyze(inputs).Current.Faults.Single();

        Assert.Equal(ChoiceFaultKind.Collider, fault.Kind);
        Assert.Contains((inputs.Graph[fault.Variable].Name, string.Join(' ', fault.Sources.Select(id => inputs.Graph[id].Name).Order())),
            new[] { ("C", "A B"), (adjusted[^1..], "B E") });
        Assert.DoesNotContain(Analyze(inputs with { Adjusted = inputs.Adjusted.Remove(fault.Fix!.Value) }).Current.Faults,
            other => other.Kind == ChoiceFaultKind.Collider);
    }

    // To ignore C leaves the path through B open, and to adjust for C opens the one through A and B.
    [Fact]
    public void VariableThatIsWrongBothWays_IsTheObstacle()
    {
        var analysis = Analyze(Ask("A*>T, A*>C, B*>C, B*>Y, C>T, T>Y"));

        Assert.False(analysis.HasAnswer);
        Assert.Equal((ChoiceFaultKind.Collider, null), (analysis.Obstacle!.Kind, analysis.Obstacle.Fix));
    }

    [Fact]
    public void Arrows_ShowTheEffectAndTheBias()
    {
        var analysis = Analyze(Tutored with { Adjusted = [] });

        Assert.Equal(ArrowKind.Bias, analysis.GetKind(Grade, Tutoring));
        Assert.Equal(ArrowKind.Bias, analysis.GetKind(Grade, Score));
        Assert.Equal(ArrowKind.Effect, analysis.GetKind(Tutoring, Practice));
        Assert.Equal(ArrowKind.Effect, analysis.GetKind(Practice, Score));
        Assert.Equal(ArrowKind.Effect, analysis.GetKind(Tutoring, Score));
        Assert.Equal(ArrowKind.Other, analysis.GetKind(ExamVersion, Score));
        Assert.Equal(ArrowKind.Other, analysis.GetKind(Tutoring, Reply));
    }

    [Fact]
    public void EffectsThatExplainTooMuch_GiveNoNumbers()
    {
        // The two causes are independent, so they explain 0.81 + 0.25 of the variance.
        var inputs = Ask("T>Y, B>Y");
        inputs = inputs with { Graph = inputs.Graph.SetEffect(0, 1, 0.9).SetEffect(2, 1, 0.5) };
        var analysis = Analyze(inputs);

        Assert.Equal(1.06, analysis.Impossible!.Value.Explained, 1e-12);
        Assert.Equal(inputs.Outcome, analysis.Impossible.Value.Variable);
        Assert.True(double.IsNaN(analysis.Effect));
        Assert.True(analysis.Current.IsValid);
    }

    [Fact]
    public void NegativeEffect_HasTheSamePowerAsAPositiveOne()
    {
        var inputs = Ask("T>Y");
        var up = Analyze(inputs).Current;
        var down = Analyze(inputs with { Graph = inputs.Graph.SetEffect(0, 1, -0.3) }).Current;

        Assert.Equal(-0.3, down.Finds, 1e-12);
        Assert.Equal(up.Power, down.Power, 1e-12);
        Assert.Equal(up.PeopleNeeded, down.PeopleNeeded);
    }

    // The effects 0.3 through M and -0.09 directly cancel. Rounding must not turn that into an effect.
    [Fact]
    public void EffectsThatCancel_NeedNoPeople()
    {
        var inputs = Ask("T>M, M>Y, T>Y");
        inputs = inputs with { Graph = inputs.Graph.SetEffect(0, 2, -0.09) };

        Assert.Null(Analyze(inputs).Current.PeopleNeeded);
        Assert.Equal(CausalInputs.Level, Analyze(inputs).Current.Power, 1e-9);
    }

    [Fact]
    public void LargeGraph_ComparesTheUsefulChoicesOnly()
    {
        // Twelve variables to choose from. Each pair of A and B is a path that one of the two blocks.
        var inputs = Ask(string.Join(", ", Enumerable.Range(1, 6).Select(i => $"A{i}>T, A{i}>B{i}, B{i}>Y")) + ", T>Y");
        var analysis = Analyze(inputs);

        Assert.Equal(4096, analysis.ChoiceCount);
        Assert.False(analysis.HasAllChoices);
        Assert.InRange(analysis.Choices.Length, 14, 100);

        // The variables next to the outcome save people, and the ones next to the cause cost people.
        Assert.Equal(["B1", "B2", "B3", "B4", "B5", "B6"], analysis.Best!.Adjusted.Select(id => inputs.Graph[id].Name));
        Assert.Contains(analysis.Choices, choice => choice.Adjusted.IsEmpty);
    }

    [Fact]
    public void Analyst_KeepsTheResults_WhenAVariableMoves()
    {
        var analyst = new CausalAnalyst();
        var first = analyst.Analyze(Tutored, TestContext.Current.CancellationToken);
        var moved = Tutored.WithGraph(Tutored.Graph.Move(Grade, 0.1, 0.9));
        var second = analyst.Analyze(moved, TestContext.Current.CancellationToken);
        var third = analyst.Analyze(moved with { People = 200 }, TestContext.Current.CancellationToken);

        Assert.Same(first.Current, second.Current);
        Assert.Same(moved, second.Inputs);
        Assert.NotEqual(first.Current.Power, third.Current.Power);
    }

    // A person can move a variable and then try a remedy. The graph has to stay as they left it.
    [Fact]
    public void Remedies_KeepTheLatestPlaces()
    {
        var analyst = new CausalAnalyst();
        var first = analyst.Analyze(Unmeasured, TestContext.Current.CancellationToken);
        var moved = Unmeasured.WithGraph(Unmeasured.Graph.Move(Grade, 0.1, 0.9));
        var remedies = analyst.Analyze(moved, TestContext.Current.CancellationToken).Remedies;

        Assert.Equal(2, remedies.Length);
        Assert.All(remedies, remedy => Assert.Equal(moved.Graph.Variables.Select(variable => (variable.Id, variable.X, variable.Y)),
            remedy.Inputs.Graph.Variables.Select(variable => (variable.Id, variable.X, variable.Y))));
        Assert.Equal(first.Remedies.Select(remedy => remedy.Choice), remedies.Select(remedy => remedy.Choice));
        Assert.True(remedies[0].Inputs.Graph[Motivation].IsMeasured);
    }

    [Fact]
    public void Analyst_RefusesInputsWithProblems() => Assert.Throws<ArgumentException>(
        "inputs", () => new CausalAnalyst().Analyze(Tutored with { Cause = null }, TestContext.Current.CancellationToken));

    private static CausalInputs WithEffects(CausalInputs inputs, params ReadOnlySpan<double> effects)
    {
        var graph = inputs.Graph;
        var arrows = graph.Arrows;
        Assert.Equal(arrows.Length, effects.Length);
        for (var i = 0; i < effects.Length; i++)
        {
            graph = graph.SetEffect(arrows[i].From, arrows[i].To, effects[i]);
        }

        return inputs.WithGraph(graph);
    }

    private static CausalAnalysis Analyze(CausalInputs inputs) =>
        new CausalAnalyst().Analyze(inputs, TestContext.Current.CancellationToken);
}
