// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using StudyDesigner.Core.Pages;
using static StudyDesigner.Core.Causal.CausalExamples;

namespace StudyDesigner.Core.Causal;

public class CausalPageTests
{
    [Fact]
    public void ValidAnalysis_AnswersTheQuestion()
    {
        var page = GetPage(Tutored);

        Assert.Equal(new(NoticeLevel.Success, "This analysis answers the question",
            "Adjusting for prior grade and exam version leaves no path that adds bias."), page.Notice);
        Assert.Equal(
            [
                new("Effect", "0.20", "SD of score per SD of tutoring", ArrowKind.Effect),
                new("This analysis finds", "0.20", "no bias"),
                new("Power", "85.1%", "with 150 people"),
                new("Size for 80% power", "132", "people in total"),
            ],
            page.Tiles);
        Assert.Equal("score ~ tutoring + prior grade + exam version", page.Regression);
        Assert.Null(page.UseBest);
        Assert.Empty(page.Remedies);
    }

    [Fact]
    public void BiasedAnalysis_OffersARepair()
    {
        var page = GetPage(Tutored with { Adjusted = [] });

        Assert.Equal((NoticeLevel.Problem, "This analysis is biased", "Prior grade affects both tutoring and score, and the analysis ignores it."),
            (page.Notice.Level, page.Notice.Title, page.Notice.Message));
        Assert.Equal("Adjust for it", page.Notice.Suggestion!.Text);
        Assert.Equal([Grade], page.Notice.Suggestion.Inputs.Adjusted);
        Assert.Equal(new("This analysis finds", "0.36", "too high by 0.16", ArrowKind.Bias), page.Tiles[1]);
        Assert.Equal(new("Power", "Not valid", "99.6% would still look significant"), page.Tiles[2]);
        Assert.Equal(new("Size for 80% power", "None", "More people do not remove bias."), page.Tiles[3]);
        Assert.Equal([Grade, ExamVersion], page.UseBest!.Inputs.Adjusted);
    }

    [Fact]
    public void UnmeasuredCause_ShowsTheWaysOut()
    {
        var page = GetPage(Unmeasured);

        Assert.Equal(new(NoticeLevel.Problem, "Adjusting does not answer the question",
            "Motivation affects both tutoring and score, and it is not measured."), page.Notice);
        Assert.Equal("0.31", page.Tiles[1].Value);
        Assert.Empty(page.Choices);
        Assert.Null(page.UseBest);
        Assert.Equal("No choice works in this graph. Each of these changes gives one that does. Another kind of analysis may work " +
            "without a change, because the page does not look for all of them.", page.ChoicesSubtitle);
        Assert.Equal(
            [
                ("Measure motivation", "Then adjust for prior grade, exam version and motivation.", "89.8%", "115"),
                ("Choose who gets tutoring at random", "Then adjust for prior grade and exam version. The effects are the same, but "
                    + "count in the standard deviations of that study.", "92.2%", "105"),
            ],
            page.Remedies.Select(row => (row.Title, row.Message, row.Power, row.People)));
        Assert.Equal(["Change", "Then", "Power with 150", "People for 80%"], page.ChoiceHeadings);
        Assert.Equal(11, page.Predictions.Length);
    }

    // Chance then decides T, and nothing that follows from it spreads in another way.
    [Fact]
    public void RandomStudy_KeepsItsStandardDeviations_IfNoEffectChanges()
    {
        var inputs = Ask("Y>T, Y>B");

        Assert.Equal("Then there is nothing that you have to adjust for.", Assert.Single(GetPage(inputs).Remedies).Message);

        // A program or a file can give an effect with more than six decimals.
        var precise = inputs.WithGraph(inputs.Graph.SetEffect(0, 2, 0.12345678));
        Assert.Equal("Then there is nothing that you have to adjust for.", Assert.Single(GetPage(precise).Remedies).Message);
    }

    [Fact]
    public void FrontDoor_IsTheAnswer()
    {
        var page = GetPage(Smoking);

        Assert.Equal(new(NoticeLevel.Problem, "Adjusting does not work, but a front-door analysis does",
            "Genotype affects both smoking and cancer, and it is not measured. But tar carries the whole effect, and an analysis " +
            "through it answers the question."), page.Notice);
        Assert.Equal("Fit both regressions, and multiply the two coefficients. In a large study this finds 0.09, the whole effect. " +
            "The app does not say how many people it needs.", page.FrontDoorSubtitle);
        Assert.Equal(
            [new("tar ~ smoking", "The coefficient of smoking"), new("cancer ~ smoking + tar", "The coefficient of tar")], page.FrontDoor);
        Assert.Equal("This relies on arrows that the graph does not have. Check that smoking affects cancer only through tar, and that " +
            "nothing you left out affects tar and also smoking or cancer.", page.FrontDoorCaution);
        Assert.Equal("Other ways to answer it", page.RemediesTitle);
        Assert.Equal("No choice works in this graph. Each of these changes gives one that does.", page.ChoicesSubtitle);
        Assert.Equal(["Measure genotype", "Choose who gets smoking at random"], page.Remedies.Select(row => row.Title));
        Assert.Equal("Not valid", page.Tiles[2].Value);
    }

    [Fact]
    public void FrontDoor_CanNeedSeveralVariables()
    {
        var page = GetPage(Ask("U*>T, U*>Y, T>M, M>Y, T>N, N>Y, W>M, W>Y"));

        Assert.EndsWith("But M and N carry the whole effect, and an analysis through them answers the question.", page.Notice.Message,
            StringComparison.Ordinal);
        Assert.StartsWith("Fit these regressions. For each of M and N, multiply the two coefficients, and then add the products.",
            page.FrontDoorSubtitle, StringComparison.Ordinal);
        Assert.Equal(
            [
                new("M ~ T", "The coefficient of T"),
                new("N ~ T", "The coefficient of T"),
                new("Y ~ T + M + N + W", "The coefficients of M and N"),
            ],
            page.FrontDoor);
    }

    // With C in both regressions, a front-door analysis through M answers this. The page does not look for that one, so it must not
    // say that nothing does. If Y affects T, there is no such analysis to look for.
    [Theory]
    [InlineData("U*>T, U*>Y, T>M, M>Y, C>T, C>M", true)]
    [InlineData("Y>T", false)]
    public void Question_MayHaveAnAnswerThatThePageDoesNotFind(string arrows, bool mayHaveOne)
    {
        var page = GetPage(Ask(arrows));

        Assert.Empty(page.FrontDoor);
        Assert.Equal(("Adjusting does not answer the question", "What would make adjusting work"), (page.Notice.Title, page.RemediesTitle));
        Assert.Equal(mayHaveOne, page.ChoicesSubtitle.Contains("Another kind of analysis may work", StringComparison.Ordinal));
    }

    [Fact]
    public void FrontDoor_IsLeftOut_IfThereIsNone()
    {
        Assert.Empty(GetPage(Unmeasured).FrontDoor);
        Assert.Equal("What would make adjusting work", GetPage(Unmeasured).RemediesTitle);
        Assert.Empty(GetPage(Tutored).FrontDoor);
    }

    [Fact]
    public void Candidates_SayWhatAdjustingDoes()
    {
        Assert.Equal(
            [
                ("Prior grade", "Affects tutoring and score", true),
                ("Exam version", "Affects only score, so it saves people", true),
                ("Distance", "Affects only tutoring, so it costs people", false),
                ("Practice", "Carries part of the effect", false),
                ("Survey reply", "Follows from tutoring and score", false),
            ],
            GetPage(Tutored).Candidates.Select(row => (row.Variable.Name, row.Caption, row.IsAdjusted)));

        // No choice is valid in this graph, so there is no number of people to save.
        Assert.Equal(["Affects only score", "Affects only tutoring", "Not measured"],
            new[] { ExamVersion, Distance, Motivation }.Select(id => GetPage(Unmeasured).Candidates.Single(row => row.Variable.Id == id).Caption));
    }

    // The page shows the captions before it has the results of an edit.
    [Fact]
    public void Candidates_LeaveOutSizesOfAnotherGraph()
    {
        var analysis = GetPage(Tutored).Analysis;
        var weaker = Tutored.WithGraph(Tutored.Graph.SetEffect(ExamVersion, Score, 0.01));

        Assert.Equal("Affects only score", GetCaption(weaker, analysis));
        Assert.Equal("Affects only score", GetCaption(Tutored, null));
        Assert.Equal("Affects only score, so it saves people", GetCaption(Tutored with { Adjusted = [], People = 90 }, analysis));

        static string GetCaption(CausalInputs inputs, CausalAnalysis? analysis) =>
            CausalPage.GetCandidates(inputs, analysis).Single(row => row.Variable.Id == ExamVersion).Caption;
    }

    [Theory]
    [InlineData("T>Y, Y>V", "Follows from Y")]
    [InlineData("T>Y, T>V", "Follows from T")]
    [InlineData("T>M, M>Y, M>V", "Follows from M")]
    [InlineData("T>V, V>Y", "Carries the whole effect")]
    [InlineData("T>V, V>Y, T>M, M>Y", "Carries part of the effect")]
    [InlineData("T>Y, V>W", "Affects neither T nor Y")]
    [InlineData("V>T, T>Y", "Affects only T, so it costs people")]
    public void Caption_FollowsTheArrows(string arrows, string caption) =>
        Assert.Equal(caption, GetPage(Ask(arrows)).Candidates.Single(row => row.Variable.Name == "V").Caption);

    // An arrow with a small effect explains less than another coefficient costs.
    [Theory]
    [InlineData(0)]
    [InlineData(0.01)]
    public void Caption_PromisesNoSavingThatTheTableDoesNotShow(double effect)
    {
        var page = GetPage(Tutored.WithGraph(Tutored.Graph.SetEffect(ExamVersion, Score, effect)));

        Assert.Equal("Affects only score", page.Candidates[1].Caption);
        Assert.Equal(("178", "179"), (GetPeople("Prior grade"), GetPeople("Prior grade and exam version")));

        string GetPeople(string name) => page.Choices.Single(row => row.Name == name).People;
    }

    [Fact]
    public void Choices_ShowTheUsefulOnesFirst()
    {
        var page = GetPage(Tutored with { Adjusted = [Practice, Reply] });

        Assert.Equal("4 of the 32 choices are valid. They all find the same effect, but some need more people.", page.ChoicesSubtitle);
        Assert.Equal(["Adjust for", "Finds", "Power with 150", "People for 80%"], page.ChoiceHeadings);
        Assert.Equal(32, page.Choices.Length);
        Assert.Equal(
            [
                new("Prior grade and exam version", false, "0.20", "85.1%", "132", null, true),
                new("Prior grade, exam version and distance", false, "0.20", "76.9%", "162", null, true),
                new("Prior grade", false, "0.20", "72.9%", "178", null, true),
                new("Prior grade and distance", false, "0.20", "63.6%", "219", null, true),
                new("Nothing", false, "0.36", "", "", "Prior grade affects both", true),
                new("Practice and survey reply", true, "0.16", "", "", "Prior grade affects both", true),
                new("Prior grade, exam version and practice", false, "0.12", "", "", "Practice carries part of the effect", true),
                new("Prior grade, exam version and survey reply", false, "0.13", "", "", "Survey reply follows from both", true),
            ],
            page.Choices.Where(row => row.IsKey));
    }

    [Theory]
    [InlineData("T>Y", "There is nothing to adjust for, so there is only one choice.")]
    [InlineData("T>Y, B>Y", "All 2 choices are valid. They all find the same effect, but some need more people.")]
    [InlineData("T>Y, C>T, C>Y", "1 of the 2 choices is valid.")]
    public void ChoicesSubtitle_CountsThem(string arrows, string subtitle) =>
        Assert.Equal(subtitle, GetPage(Ask(arrows)).ChoicesSubtitle);

    [Fact]
    public void Predictions_NameThePeopleWhoAreAlike()
    {
        var page = GetPage(Tutored);

        Assert.Equal(12, page.Predictions.Length);
        Assert.Contains(new("Prior grade and exam version", "among all people"), page.Predictions);
        Assert.Contains(new("Prior grade and practice", "among people with the same tutoring"), page.Predictions);
        Assert.StartsWith("Every pair", GetPage(Ask("T>Y")).PredictionsSubtitle, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("U*>P, P>T, U*>Y, T>Y", "", "U affects both T and Y, and it is not measured. Adjusting for P closes this path.", "Adjust for P")]
    [InlineData("X>T, X>Y, A*>T, A*>X, B>X, B>Y, T>Y", "X",
        "X follows from A and B. Adjusting for it links the two, and that adds bias. Adjusting for B closes this path.", "Adjust for B")]
    [InlineData("X>P, P>T, X>Q, Q>Y, T>Y", "",
        "X affects both T and Y, and the analysis ignores it. Adjusting for Q closes this path.", "Adjust for Q")]
    [InlineData("T>M, M>Y", "M", "M carries part of the effect, and the analysis removes that part.", "Do not adjust for it")]
    [InlineData("T>Y, Y>R", "R", "R follows from Y, so adjusting for it adds bias.", "Do not adjust for it")]
    [InlineData("A>T, A>C, B>C, B>Y, T>Y", "C", "C follows from A and B. Adjusting for it links the two, and that adds bias.", "Do not adjust for it")]
    [InlineData("T>M, M>Y, M>K", "K", "K follows from M, which carries part of the effect. Adjusting for it adds bias.", "Do not adjust for it")]
    [InlineData("Y>T", "", "Y affects T. An analysis cannot tell that from an effect the other way.", null)]
    public void Notice_ExplainsTheFault(string arrows, string adjusted, string message, string? button)
    {
        var page = GetPage(Ask(arrows, adjusted));

        Assert.Equal(message, page.Notice.Message);
        Assert.Equal(button, page.Notice.Suggestion?.Text);
        if (button is not null)
        {
            Assert.Equal(NoticeLevel.Success, GetPage(page.Notice.Suggestion!.Inputs).Notice.Level);
        }
    }

    [Fact]
    public void NoEffect_IsNotAProblem()
    {
        var page = GetPage(Ask("P>T, P>Y", "P"));

        Assert.Equal(new(NoticeLevel.Information, "There is no effect to find", "Nothing in this graph leads from T to Y."), page.Notice);
        Assert.Equal(["0.00", "0.00", "None", "None"], page.Tiles.Select(tile => tile.Value));
        Assert.Equal("2.5% would be significant by chance", page.Tiles[2].Caption);
        Assert.EndsWith("would find an effect that is not there", GetPage(Ask("P>T, P>Y")).Tiles[2].Caption, StringComparison.Ordinal);
    }

    [Fact]
    public void BiasThatChangesTheSign_PointsTheWrongWay()
    {
        var inputs = Ask("P>T, P>Y, T>Y");
        inputs = inputs with { Graph = inputs.Graph.SetEffect(0, 1, 0.6).SetEffect(0, 2, 0.6).SetEffect(1, 2, -0.1) };
        var page = GetPage(inputs);

        // The bias is 0.6 times 0.6.
        Assert.Equal(("0.26", "too high by 0.36"), (page.Tiles[1].Value, page.Tiles[1].Caption));
        Assert.EndsWith("would point the wrong way", page.Tiles[2].Caption, StringComparison.Ordinal);
    }

    [Fact]
    public void StrongEffects_NeedAChange()
    {
        var inputs = Ask("T>Y, B>Y");
        var page = GetPage(inputs with { Graph = inputs.Graph.SetEffect(0, 1, 0.9).SetEffect(2, 1, 0.5) });

        Assert.Equal(new(NoticeLevel.Problem, "Some effects are too strong",
            "Together, the causes of Y would explain 106.0% of it. Make one of their effects smaller."), page.Notice);
        Assert.Empty(page.Tiles);
        Assert.Empty(page.Choices);
    }

    [Fact]
    public void Problems_SayWhatIsMissing()
    {
        Assert.Equal(new(NoticeLevel.Information, "Start with the question", "Choose the cause. The results appear here."),
            CausalPage.ForProblems(Tutored with { Cause = null }).Notice);
        Assert.Equal("Choose the outcome. The results appear here.",
            CausalPage.ForProblems(Tutored with { Outcome = null }).Notice.Message);
        Assert.Equal("Choose the cause and the outcome. The results appear here.",
            CausalPage.ForProblems(Tutored with { Cause = null, Outcome = null }).Notice.Message);
        Assert.Equal("Enter a whole number from 20 to 100,000.", CausalPage.ForProblems(Tutored with { People = 5 }).Notice.Message);
        Assert.Equal("Some inputs need a change",
            CausalPage.ForProblems(Tutored with { People = 5, TargetPercent = 0 }).Notice.Title);
        Assert.Equal(5, CausalPage.ForProblems(Tutored with { People = 5 }).Candidates.Length);
    }

    // The two pages have to agree about one study.
    [Fact]
    public void Study_HasTheSamePowerOnTheOtherPage()
    {
        var page = GetPage(Tutored);
        var study = page.CreateStudy(new() { StandardDeviation = 15 })!;

        Assert.Empty(study.GetProblems());
        Assert.Equal((3, 15, 1.5, 150), (study.Gain, study.StandardDeviation, study.GainStandardDeviation, study.Size));
        Assert.Equal("score ~ tutoring + prior grade + exam version", study.Regression!.ToFormula());
        var plan = new StudyPlanner().Plan(study, TestContext.Current.CancellationToken);
        Assert.Equal(page.Analysis!.Current.Power, plan.Planned.Power, 1e-12);
        Assert.Equal(page.Analysis.Current.PeopleNeeded, plan.SizeForPower.Size);
    }

    [Fact]
    public void Study_NeedsAValidAnalysisWithAnEffect()
    {
        Assert.Null(GetPage(Tutored with { Adjusted = [] }).CreateStudy(new()));
        Assert.Null(GetPage(Unmeasured).CreateStudy(new()));
        Assert.Null(GetPage(Ask("P>T, P>Y", "P")).CreateStudy(new()));
        Assert.Null(CausalPage.ForProblems(Tutored with { People = 5 }).CreateStudy(new()));

        // A lower score is the improvement there, so the gain is positive. An empty box gets its usual value.
        var study = GetPage(Tutored.WithGraph(Tutored.Graph.SetEffect(Tutoring, Score, -0.5))).CreateStudy(new() { StandardDeviation = double.NaN })!;
        Assert.Equal((4.2, 10), (study.Gain, study.StandardDeviation));
        Assert.Equal("The gain is how far one SD more tutoring lowers score among people with the same prior grade and exam version.",
            InputLabels.Regression(study));
        Assert.False(GetPage(Tutored).CreateStudy(new())!.Regression!.LowersOutcome);
    }

    // One SD more of T adds 1.2 SD, which is more points than the other page accepts.
    [Fact]
    public void LargeStudy_IsCompleteOnTheOtherPage()
    {
        var inputs = Ask("P>T, P>Y, T>Y", "P");
        var page = GetPage(inputs.WithGraph(inputs.Graph.SetEffect(0, 1, 0.8).SetEffect(0, 2, -0.8).SetEffect(1, 2, 1.2)));

        var study = page.CreateStudy(new() { StandardDeviation = 90_000 })!;
        Assert.Empty(study.GetProblems());
        Assert.Equal((12, 10), (study.Gain, study.StandardDeviation));
        Assert.Equal(96_000, page.CreateStudy(new() { StandardDeviation = 80_000 })!.Gain);
    }

    // The other page has to accept each study that this one offers, however small the points or the effect are.
    [Theory]
    [InlineData(0.3, 0.001, 0.0003, 0.001)]
    [InlineData(0.01, 0.001, 0.00001, 0.001)]
    [InlineData(0.0001, 0.001, 0.0000001, 0.001)]
    [InlineData(0.000001, 0.00099, 0.00001, 10)]
    [InlineData(0.00000001, 0.001, 0.0000001, 10)]
    public void SmallStudy_IsCompleteOnTheOtherPage(double effect, double deviation, double gain, double points)
    {
        var inputs = Ask("T>Y");
        var page = GetPage(inputs.WithGraph(inputs.Graph.SetEffect(0, 1, effect)));
        var study = page.CreateStudy(new() { StandardDeviation = deviation })!;

        Assert.Empty(study.GetProblems());
        Assert.Equal((gain, points, gain / 2), (study.Gain, study.StandardDeviation, study.GainStandardDeviation));
        var plan = new StudyPlanner().Plan(study, TestContext.Current.CancellationToken);
        Assert.Equal(page.Analysis!.Current.Power, plan.Planned.Power, 1e-9);
        Assert.NotEmpty(PlanPage.Create(plan).Charts);
        if (page.Analysis.Current.PeopleNeeded is { } people)
        {
            Assert.Equal(people, plan.SizeForPower.Size);
        }
    }
}
