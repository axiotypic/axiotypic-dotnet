// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace StudyDesigner.Core.Pages;

public class InputLabelsTests
{
    [Fact]
    public void PlausibleGains_HaveARange_OnceTheInputsSayIt()
    {
        Assert.Equal("About 95% of plausible gains are from \u22120.9 to 10.9 points.", InputLabels.PlausibleGains(Examples.Plan));
        Assert.Null(InputLabels.PlausibleGains(new()));
        Assert.Null(InputLabels.PlausibleGains(Examples.Plan with { GainIsUncertain = false }));
        Assert.Null(InputLabels.PlausibleGains(Examples.Plan with { GainStandardDeviation = double.NaN }));
    }

    [Fact]
    public void Designs_AreInTheOrderOfTheirValues()
    {
        var designs = InputLabels.GetDesigns(Examples.Regression);

        Assert.Equal("Two independent groups", designs[(int)StudyDesign.TwoGroups]);
        Assert.Equal("The same people twice", designs[(int)StudyDesign.Paired]);
        Assert.Equal("One group", designs[(int)StudyDesign.OneGroup]);
        Assert.Equal("From the causal graph", designs[(int)StudyDesign.Regression]);

        // Without a graph there is no regression to choose.
        Assert.Equal(designs.Take(3), InputLabels.GetDesigns(Examples.Plan));
    }

    [Fact]
    public void Regression_SaysWhatAGainIs()
    {
        Assert.Equal("The gain is what one SD more tutoring adds to score among people with the same prior grade and exam version.",
            InputLabels.Regression(Examples.Regression));
        Assert.Equal("The gain is what one SD more tutoring adds to score.",
            InputLabels.Regression(Examples.Regression with { Regression = new("Tutoring", "Score", [], 1) }));
        Assert.Equal("The gain is how far one SD more dose lowers pain.",
            InputLabels.Regression(Examples.Regression with { Regression = new("Dose", "Pain", [], 1, LowersOutcome: true) }));
        Assert.Null(InputLabels.Regression(Examples.Regression with { Design = StudyDesign.OneGroup }));
    }
}
