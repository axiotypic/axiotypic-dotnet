// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Content;
using Axiotypic.DataFrames;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Causal.Modeling;

public sealed class ModelCheckTests
{
    [Fact]
    public void PriorAttainmentSufficesForAdjustmentButPracticeIsAlsoAParent()
    {
        var builder = new DagBuilder();
        var tutoring = builder.AddObservedVariable("tutoring");
        var prior = builder.AddObservedVariable("prior");
        var practice = builder.AddObservedVariable("practice");
        var passed = builder.AddObservedVariable("passed");
        builder.AddArrow(prior, tutoring);
        builder.AddArrow(prior, passed);
        builder.AddArrow(tutoring, passed);
        builder.AddArrow(tutoring, practice);
        builder.AddArrow(practice, passed);
        var dag = builder.Build();
        var t = Formula.Continuous<int>("tutoring");
        var s = Formula.Continuous<int>("prior");
        DataFrame students = [
            Series.Create([0, 1, 0, 1], name: "tutoring"),
            Series.Create([0, 0, 1, 1], name: "prior"),
            Series.Create([0, 1, 1, 1], name: "passed")
        ];
        var spec = Formula.Bernoulli("passed").On(Formula.Intercept + t * s).Bind(students);
        var check = dag.TotalEffect(tutoring, passed).CheckOutcome(spec);
        Assert.True(check.Passed);
        Assert.Equal([prior], check.Formula!.Variables);
        Assert.Equal([ModelCode.TreatmentInteraction, ModelCode.ConditionalOddsRatio],
            check.Diagnostics.Select(d => d.Code));
        var local = dag.CheckMechanism(passed, spec);
        Assert.Equal(ModelResult.Fail, local.Result);
        var omission = Assert.Single(local.Diagnostics);
        Assert.Equal(ModelCode.OmittedParent, omission.Code);
        Assert.Equal([practice], omission.Variables);
        var review = dag.CheckMechanism(passed, spec, mode: MechanismMode.Review);
        Assert.True(review.Passed);
        Assert.Equal(ModelSeverity.Advisory, Assert.Single(review.Diagnostics).Severity);

        CheckFindings(check, "The model passed the check.");
        CheckFindings(local, "The model failed the check.");
        CheckFindings(review, "The model passed the check.");
        Assert.Contains("practice", local.ToString(), StringComparison.Ordinal);

        var unverified = check.WithUnverifiedInput("x|y\n\u202Ez");
        CheckFindings(unverified, "The model could not be verified.");
        Assert.Contains(@"x|y\n\u202Ez", unverified.ToString(), StringComparison.Ordinal);
        Assert.Contains(@"x\|y\\n\\u202Ez", MarkdownContentWriter.Render(unverified), StringComparison.Ordinal);
        Assert.Contains(@"x|y\n\u202Ez", HtmlContentWriter.Render(unverified), StringComparison.Ordinal);
    }

    private static void CheckFindings(ModelCheck check, string verdict)
    {
        var content = check.ToContent(new ContentOptions { MaxRows = 1 });
        var first = Assert.IsType<ParagraphBlock>(content.Blocks[0]);
        Assert.Equal(verdict, Text(Assert.Single(first.Lines)));
        Assert.Equal(1 + check.Diagnostics.Count, content.Blocks.Length);
        for (int i = 0; i < check.Diagnostics.Count; i++)
        {
            var finding = check.Diagnostics[i];
            var callout = Assert.IsType<CalloutBlock>(content.Blocks[i + 1]);
            Assert.Equal(finding.Severity == ModelSeverity.Advisory ? CalloutKind.Note : CalloutKind.Warning, callout.Kind);
            Assert.Contains(finding.Severity.ToString(), Text(callout.Text), StringComparison.Ordinal);
            Assert.Contains(finding.Code.ToString(), Text(callout.Text), StringComparison.Ordinal);
            Assert.Contains(finding.Message, Text(callout.Text), StringComparison.Ordinal);
        }

        Assert.Equal(TextContentWriter.Render(content), check.ToString());
        static string Text(RichText text) => string.Concat(text.Runs.Select(run => run.Text));
    }
}
