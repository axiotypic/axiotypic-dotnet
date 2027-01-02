// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using static StudyDesigner.Core.Causal.CausalExamples;

#pragma warning disable CA5394 // The test graphs need a repeatable sequence, not a secure one.

namespace StudyDesigner.Core.Causal;

public class CausalAnalystTests
{
    // The expected values come from NumPy, which solves the regression from the covariance of all variables, and SciPy 1.18.1,
    // which gives the power: the noncentral t distribution, averaged over the chi-squared distribution of what the other variables
    // leave of the cause.
    [Theory]
    [InlineData(new[] { Grade, ExamVersion }, 0.2, 0.7969435661444589, 0.8511812558921721, 132)]
    [InlineData(new[] { Grade, ExamVersion, Distance }, 0.2, 0.8857532520569212, 0.7692538872503489, 162)]
    [InlineData(new[] { Grade }, 0.2, 0.9360504666899516, 0.7294464307485791, 178)]
    [InlineData(new[] { Grade, Distance }, 0.2, 1.0403619279733716, 0.6362177360042589, 219)]
    [InlineData(new int[0], 0.36, 0.932952303175248, 0.995581800884883, null)]
    [InlineData(new[] { Grade, ExamVersion, Practice }, 0.12, 0.8308658707866723, 0.4097439086867885, null)]
    [InlineData(new[] { Grade, ExamVersion, Reply }, 0.12826578188903345, 0.8234608902252759, 0.4629576947928526, null)]
    [InlineData(new[] { ExamVersion, Distance, Practice, Reply }, 0.21903539196956323, 0.9591786106302447, 0.7754925362474173, null)]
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

    // With 20 people, T varies so little in some studies that they miss even an effect this large. SciPy gives the power, and in 400,000
    // simulated studies it was 0.99590 with a standard error of 0.0001. With the usual standard error in each study, it would be
    // 0.99937, and 20 people would seem enough.
    [Fact]
    public void SmallStudy_CanHaveACauseThatVariesLittle()
    {
        var inputs = Ask("T>Y");
        var analysis = Analyze(inputs with { Graph = inputs.Graph.SetEffect(0, 1, 0.8), People = 20, TargetPercent = 99.9 });

        Assert.Equal(0.9958459023509348, analysis.Current.Power, 1e-9);
        Assert.Equal(24, analysis.Current.PeopleNeeded);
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
                Assert.Equal(0.8976741015055185, measure.Choice.Power, 1e-9);
                Assert.Equal(115, measure.Choice.PeopleNeeded);
            },
            randomize =>
            {
                Assert.Equal((null, true), (randomize.Measured, randomize.IsRandom));
                Assert.Equal([Grade, ExamVersion], randomize.Choice.Adjusted);

                // NumPy and SciPy, and 40,000 simulated studies: 0.9229 with a standard error of 0.0013.
                Assert.Equal(0.9224321634239432, randomize.Choice.Power, 1e-5);
                Assert.Equal(105, randomize.Choice.PeopleNeeded);
            });
    }

    // Prior grade raises tutoring. If it also raises the score, the scores spread less without the first of these, and more if it
    // lowers the score. The numbers are from NumPy and SciPy. In 40,000 simulated studies each, the power was 0.8248 and 0.7567,
    // with standard errors of 0.0019 and 0.0021.
    [Theory]
    [InlineData(0.4, 0.8224288567683334, 142, 0.4134, 0.4651, 0.124, 0.2067)]
    [InlineData(-0.4, 0.7561985276756911, 167, -0.3878, 0.4363, 0.1163, 0.1939)]
    public void RandomStudy_KeepsWhatChanceAddsToEachVariable(
        double effect, double power, int people, double grade, double version, double tutoring, double practice)
    {
        var graph = Tutored.Graph.SetMeasured(Grade, false).SetEffect(Grade, Score, effect);
        var random = Analyze(Tutored.WithGraph(graph)).Remedies.Single(remedy => remedy.IsRandom);
        var after = random.Inputs.Graph;

        Assert.Equal(power, random.Choice.Power, 1e-5);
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

    // P lowers T and raises Y, and T raises Y, so most of what they do to Y cancels: 2 x 1.58^2 x (1 - 0.8) = 0.99856. Without the
    // arrow from P to T nothing cancels. The two then explain 4.9928 next to the 0.00144 of chance, which is more than 99.9%.
    [Fact]
    public void RandomStudy_IsLeftOut_IfNoDataCanHaveItsEffects()
    {
        var inputs = Ask("P*>T, P*>Y, T>Y");
        var (hidden, cause, outcome) = (0, inputs.Cause!.Value, inputs.Outcome!.Value);
        var analysis = Analyze(inputs.WithGraph(
            inputs.Graph.SetEffect(hidden, cause, -0.8).SetEffect(hidden, outcome, 1.58).SetEffect(cause, outcome, 1.58)));

        Assert.Null(analysis.Impossible);
        Assert.Equal([((int?)hidden, false)], analysis.Remedies.Select(remedy => (remedy.Measured, remedy.IsRandom)));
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

    // The path from T to Y has colliders at C and D. D is first in the graph, but A and B meet at C.
    [Fact]
    public void Fault_NamesTheCausesOfItsOwnCollider()
    {
        var inputs = Ask("A>D, A>T, A>C, B>C, B>D, E>D, E>Y, T>Y", "C D");
        inputs = inputs.WithGraph(inputs.Graph.Remove(Find("A"), Find("D")));
        var analysis = Analyze(inputs);

        Assert.All(analysis.Choices.SelectMany(choice => choice.Faults), fault =>
            Assert.All(fault.Sources, source => Assert.NotNull(inputs.Graph.Find(source, fault.Variable))));
        Assert.Equal((Find("C"), Find("C")), (analysis.Current.Faults[0].Variable, analysis.Current.Faults[0].Fix));

        int Find(string name) => inputs.Graph.Variables.Single(variable => variable.Name == name).Id;
    }

    // X affects both T and Y, and it also follows from A and B, which affect one each. So X alone is not enough, and to leave it out
    // is no better. Each graph starts from every choice.
    [Theory]
    [InlineData("X>T, X>Y, A>T, A>X, B>X, B>Y, T>Y")]
    [InlineData("X>T, X>Y, A*>T, A*>X, B>X, B>Y, T>Y")]
    public void Fixes_LeadToAValidChoice(string arrows)
    {
        var inputs = Ask(arrows);
        foreach (var choice in Analyze(inputs).Choices)
        {
            var now = inputs with { Adjusted = [.. choice.Adjusted] };
            var steps = 0;
            while (Analyze(now).MainFault is { } fault)
            {
                Assert.True(steps++ < inputs.Graph.Variables.Length, $"The fixes from {string.Join(' ', choice.Adjusted)} do not end.");
                now = now.WithAdjusted(fault.Fix!.Value, !now.Adjusted.Contains(fault.Fix.Value));
            }

            Assert.True(Analyze(now).Current.IsValid);
        }
    }

    // The library also accepts sets with variables that the analysis can do without: B in the second graph, and A or M in the third.
    // In the fourth, W affects both M and Y, so the second regression needs it.
    [Theory]
    [InlineData("U*>T, U*>Y, T>M, M>Y", "M", "")]
    [InlineData("U*>T, U*>Y, T>M, M>Y, B>Y", "M", "")]
    [InlineData("U*>T, U*>Y, T>A, A>M, M>Y", "A", "")]
    [InlineData("U*>T, U*>Y, T>M, M>Y, W>M, W>Y", "M", "W")]
    [InlineData("U*>T, U*>Y, T>M, M>Y, T>N, N>Y", "M N", "")]
    public void FrontDoor_AnswersWhatNoChoiceCan(string arrows, string carriers, string others)
    {
        var inputs = Ask(arrows);
        var analysis = Analyze(inputs);

        Assert.False(analysis.HasAnswer);
        Assert.Equal(carriers, Names(analysis.FrontDoor!.Carriers));
        Assert.Equal(others, Names(analysis.FrontDoor.Others));
        Assert.Equal(analysis.Effect, analysis.FrontDoor.Finds, 1e-12);
        Assert.Equal(analysis.FrontDoor.Carriers.Length, analysis.FrontDoor.Steps.Length);

        string Names(IEnumerable<int> ids) => string.Join(' ', ids.Select(id => inputs.Graph[id].Name));
    }

    [Theory]
    [InlineData("U*>T, U*>Y, T>M, M>Y, T>Y")]
    [InlineData("U*>T, U*>Y, T>M*, M*>Y")]
    [InlineData("U*>T, U*>Y, U*>M, T>M, M>Y")]
    [InlineData("U*>T, U*>Y")]
    [InlineData("Y>T")]
    [InlineData("C>T, C>Y, T>M, M>Y")]
    public void FrontDoor_IsNotThere_IfItFailsOrAChoiceWorks(string arrows) => Assert.Null(Analyze(Ask(arrows)).FrontDoor);

    // The regressions know nothing about the rule for the arrows, so they would show an analysis that the page should not offer.
    [Fact]
    public void FrontDoor_FindsTheEffect()
    {
        var random = new Random(20270101);
        var found = 0;
        for (var graphs = 0; graphs < 400; graphs++)
        {
            // The first variable is hidden and affects the cause, 1, and the outcome, 6. No arrow goes from the cause to the outcome.
            var arrows = (from cause in Enumerable.Range(0, 7)
                          from effect in Enumerable.Range(cause + 1, 6 - cause)
                          where (cause, effect) is (0, 1) or (0, 6) || ((cause, effect) is not (1, 6) && random.NextDouble() < 0.35)
                          select new GraphArrow(cause, effect, (0.15 + (0.25 * random.NextDouble())) * (random.Next(2) == 0 ? -1 : 1)))
                .ToList();
            var analysis = Analyze(new()
            {
                Graph = CausalGraph.Create(Enumerable.Range(0, 7).Select(id => new GraphVariable(id, "V" + id, id > 0, 0, 0)), arrows),
                Cause = 1,
                Outcome = 6,
            });
            if (analysis is { Impossible: null, FrontDoor: { } frontDoor })
            {
                Assert.True(double.Abs(frontDoor.Finds - analysis.Effect) < 1e-9,
                    $"Graph {graphs}: finds {frontDoor.Finds}, effect {analysis.Effect}.");
                found++;
            }
        }

        Assert.True(found > 50, $"{found} front-door analyses are too few to compare.");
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

    // The direct effect of -0.09 and the 0.3 times 0.3 through M cancel. They still do if chance decides T, even though the standard
    // deviation of M changes.
    [Fact]
    public void RandomStudy_KeepsEffectsThatCancel()
    {
        var inputs = Ask("U*>T, U*>Y, U*>M, T>M, M>Y, T>Y");
        var (hidden, cause, outcome, middle) = (0, 1, 2, 3);
        var graph = inputs.Graph.SetEffect(hidden, cause, 0.4).SetEffect(hidden, outcome, 0.4).SetEffect(cause, outcome, -0.09);
        var remedy = Analyze(inputs.WithGraph(graph)).Remedies.Single(remedy => remedy.IsRandom);
        var random = Analyze(remedy.Inputs);

        Assert.NotEqual(0.3, remedy.Inputs.Graph.Find(middle, outcome)!.Effect, 1e-3);
        Assert.Equal(0, remedy.Choice.Finds, 1e-15);
        Assert.Null(remedy.Choice.PeopleNeeded);
        Assert.Equal(0, random.Effect, 1e-15);
        Assert.Null(CausalPage.Create(random).CreateStudy(new()));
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

    // Eleven variables affect Y, but only two of them much. SciPy gives 59 people with these two and 67 with all eleven.
    [Theory]
    [InlineData("")]
    [InlineData("A B")]
    public void LargeGraph_HasTheChoiceThatNeedsTheFewestPeople(string adjusted)
    {
        var inputs = Ask("T>Y, A>Y, B>Y, " + string.Join(", ", Enumerable.Range(1, 9).Select(i => $"C{i}>Y")), adjusted);
        var graph = inputs.Graph.Arrows.Aggregate(inputs.Graph, (graph, arrow) => graph.SetEffect(
            arrow.From, arrow.To, graph[arrow.From].Name switch { "T" => 0.3, "A" or "B" => 0.4, _ => 0.01 }));
        var analysis = Analyze(inputs with { Graph = graph });

        Assert.False(analysis.HasAllChoices);
        Assert.Equal(["A", "B"], analysis.Best!.Adjusted.Select(id => graph[id].Name));
        Assert.Equal(59, analysis.Best.PeopleNeeded);
        Assert.Equal(67, analysis.Choices.Single(choice => choice.Adjusted.Length == 11).PeopleNeeded);
    }

    // A variable without arrows helps nobody, but with it the graph has too many choices to compare all of them.
    [Fact]
    public void UsefulChoices_HaveTheBestOfAllChoices()
    {
        var random = new Random(20270101);
        var compared = 0;
        for (var graphs = 0; graphs < 12; graphs++)
        {
            var arrows = from cause in Enumerable.Range(0, 12)
                         from effect in Enumerable.Range(cause + 1, 11 - cause)
                         where (cause, effect) is (6, 11) || random.NextDouble() < 0.25
                         select new GraphArrow(cause, effect, (0.05 + (0.3 * random.NextDouble())) * (random.Next(2) == 0 ? -1 : 1));
            var inputs = new CausalInputs
            {
                Graph = CausalGraph.Create(Enumerable.Range(0, 12).Select(id => new GraphVariable(id, "V" + id, true, 0, 0)), arrows),
                Cause = 6,
                Outcome = 11,
            };
            var (all, useful) = (Analyze(inputs), Analyze(inputs.WithGraph(inputs.Graph.AddVariable().Graph)));
            Assert.Equal((true, false), (all.HasAllChoices, useful.HasAllChoices));
            if (all.Impossible is null)
            {
                Assert.Equal(all.Best!.PeopleNeeded, useful.Best!.PeopleNeeded);
                Assert.Equal(all.Best.Power, useful.Best.Power, 1e-9);
                compared++;
            }
        }

        Assert.True(compared > 5, $"{compared} graphs are too few to compare.");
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

    private static CausalAnalysis Analyze(CausalInputs inputs) =>
        new CausalAnalyst().Analyze(inputs, TestContext.Current.CancellationToken);
}
