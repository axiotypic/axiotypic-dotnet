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
        Assert.Equal("Two independent groups", InputLabels.Designs[(int)StudyDesign.TwoGroups]);
        Assert.Equal("The same people twice", InputLabels.Designs[(int)StudyDesign.Paired]);
        Assert.Equal("One group", InputLabels.Designs[(int)StudyDesign.OneGroup]);
    }
}
