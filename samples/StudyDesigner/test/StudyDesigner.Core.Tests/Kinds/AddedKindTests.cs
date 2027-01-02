// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using StudyDesigner.Core.Forms;
using StudyDesigner.Core.Pages;

namespace StudyDesigner.Core.Kinds;

/// <summary>Adds a kind of study that the core does not know, and uses it in the way the window does.</summary>
public class AddedKindTests
{
    private static readonly StudyDraft s_draft =
        new StudyDraft([.. StudyKinds.All, PrecisionStudy.Instance]).Choose(PrecisionStudy.Instance);

    [Fact]
    public void Form_ChangesTheInputsAndShowsTheirProblems()
    {
        var items = GetItems(s_draft);
        var people = Assert.IsType<NumberField>(items[0]);

        // Nobody has entered the people yet, so that is not a mistake.
        Assert.Null(people.Problem);
        Assert.Equal("Start with the people", StudyPage.ForProblems(s_draft.Inputs).Notice?.Title);

        var draft = s_draft.Change(inputs => people.Change(inputs, 1.5));
        Assert.Equal("Enter a whole number from 2 to 1,000.", Assert.IsType<NumberField>(GetItems(draft)[0]).Problem);

        var table = Assert.IsType<TableField>(items[1]);
        draft = draft.Change(inputs => table.Change(people.Change(inputs, 100), 1, 0, 30));
        Assert.Equal([10.0, 30], Assert.IsType<TableField>(GetItems(draft)[1]).Rows.Select(row => row.Values[0]));
        Assert.Empty(draft.Inputs.GetProblems());

        static IReadOnlyList<FormItem> GetItems(StudyDraft draft) => Assert.Single(draft.Inputs.Kind.GetForm(draft.Inputs)).Items;
    }

    [Fact]
    public void FieldWithTwoProblems_ShowsTheFirst()
    {
        var inputs = new OtherInputs([new("People", "Too many."), new("People", "Not a whole number."), new("Spread", "Too small.")]);
        var fields = FieldFactory.For(inputs);

        Assert.Equal("Too many.", fields.Number("People", "People", 1.5, static (old, _) => old).Problem);
        Assert.Equal("Too small.", fields.Number("Spread", "Spread", 0, static (old, _) => old).Problem);
        Assert.Equal(new(true, "One input needs a change", "Too many."),
            StudyPage.ForProblems(new OtherInputs(inputs.Problems.RemoveAt(2))).Notice);
    }

    [Fact]
    public void InputsThatStartEmpty_AreAllNamed()
    {
        // An empty number can also fail another check of its field.
        var inputs = new OtherInputs(
        [
            new("People", "Enter the number of people.") { Start = "Start with the people" }, new("People", "Not a whole number."),
            new("Gain", "Enter the gain you expect.") { Start = "Start with the gain" },
        ]);

        Assert.Null(FieldFactory.For(inputs).Number("People", "People", double.NaN, static (old, _) => old).Problem);
        Assert.Equal(new(false, "Start with the people",
                "Enter the number of people. Enter the gain you expect. The results appear here."),
            StudyPage.ForProblems(inputs).Notice);
    }

    [Fact]
    public void InputThatStartsEmpty_IsNamedNextToAnotherProblem()
    {
        // The form marks only the table, so the page has to ask for the people.
        var inputs = new PrecisionInputs { Spreads = [0, 20] };
        var fields = Assert.Single(inputs.Kind.GetForm(inputs)).Items.Cast<FormField>();

        Assert.Equal([null, "Enter two numbers above 0."], fields.Select(field => field.Problem));
        Assert.Equal(new(true, "Some inputs need a change",
                "Enter the number of people. Each input with a message says what to enter."),
            StudyPage.ForProblems(inputs).Notice);
    }

    // By hand: 1.96 standard errors of 10 and 20 divided by the square root of 100.
    [Fact]
    public void PageAndReport_ComeFromTheModule()
    {
        var inputs = new PrecisionInputs { People = 100 };
        Assert.Null(inputs.Kind.CreateSimulation(inputs));

        var page = new StudyCalculator().Calculate(inputs, TestContext.Current.CancellationToken);
        Assert.Equal(["1.96", "3.92"], page.Tiles.Select(tile => tile.Value));

        var report = StudyReport.ToMarkdown(page);
        Assert.Contains("| Design | How precise a mean is |", report, StringComparison.Ordinal);
        Assert.Contains("| Standard deviation of Spelling | 20 points |", report, StringComparison.Ordinal);
        Assert.Contains("| Reading | 1.96 |", report, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Tier", "Functional")]
    public async Task Code_PrintsTheNumbersOfThePage()
    {
        using var program = new ShownProgram();
        Assert.Equal(["Reading: 1.96", "Spelling: 3.92"],
            await program.RunAsync(PrecisionStudy.Instance.CreateCode(new PrecisionInputs { People = 100 } as StudyInputs)));
    }

    [Fact]
    public void Kind_RefusesInputsThatItCannotUse()
    {
        StudyKind kind = PrecisionStudy.Instance;

        Assert.Throws<ArgumentException>(() => kind.GetForm(Examples.Plan.ToInputs()));
        Assert.Throws<ArgumentException>(() => kind.CreateCode(new PrecisionInputs()));
        Assert.Throws<ArgumentException>(() => kind.GetAssumptions(new PrecisionInputs()));

        // Both are studies of means, but they are not the same kind.
        Assert.Throws<ArgumentException>(() => MeansStudy.Paired.CreateCode(Examples.Plan.ToInputs()));
    }

    /// <summary>Inputs with the problems that a test needs.</summary>
    private sealed record OtherInputs(ImmutableArray<InputProblem> Problems) : StudyInputs
    {
        public override StudyKind Kind => PrecisionStudy.Instance;

        public override ImmutableArray<InputProblem> GetProblems() => Problems;
    }
}
