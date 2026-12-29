// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Causal.Samples;

[Trait("Tier", "Functional")]
public sealed class TutoringSampleTests
{
    [Theory]
    [InlineData("Tutoring.cs")]
    [InlineData("Tutoring.fsx")]
    public async Task TheProgramPrintsTheTwoDecisionsForEachSpecification(string sample)
    {
        var lines = await SampleProgram.OutputAsync(sample);
        Assert.Equal(7, lines.Count(line => line.StartsWith("- ", StringComparison.Ordinal)));
        Assert.Contains("- passed -> reply", lines);
        Assert.Equal([
            "Predictors                 Total effect                       Direct inputs",
            "-------------------------  ---------------------------------  -------------------------------------------------",
            "Tutoring                   OpenBackDoor                       OmittedParent (prior), OmittedParent (practice)",
            "Tutoring, prior            Pass                               OmittedParent (practice)",
            "Tutoring, prior, practice  BlockedCausalPath                  Pass",
            "Tutoring, prior, reply     OutcomeDescendant, OpenedCollider  UnexpectedInput (reply), OmittedParent (practice)",
            "Prior, practice            TreatmentAbsent                    OmittedParent (tutoring)"
        ], lines[^7..]);
    }
}
