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
        Assert.Equal([
            "Inputs | Total effect | Mechanism",
            "tutoring | OpenBackDoor | OmittedParent(prior), OmittedParent(practice)",
            "tutoring, prior | Pass | OmittedParent(practice)",
            "tutoring, prior, practice | BlockedCausalPath | Pass",
            "tutoring, prior, reply | OutcomeDescendant, OpenedCollider | OmittedParent(practice), UnexpectedInput(reply)",
            "prior, practice | TreatmentAbsent | OmittedParent(tutoring)"
        ], lines);
    }
}
