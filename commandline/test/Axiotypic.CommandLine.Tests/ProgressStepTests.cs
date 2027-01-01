// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.CommandLine.Tests;

public sealed class ProgressStepTests
{
    [Fact]
    public void A_default_step_has_an_empty_name()
    {
        var (name, completed, total) = default(ProgressStep);

        Assert.Equal(("", 0L, null), (name, completed, total));
        Assert.Equal("", default(ProgressStep).Name);
        Assert.All(new ProgressStep[2], step => Assert.Equal("", step.Name));
        Assert.Equal("", (default(ProgressStep) with { Completed = 3 }).Name);
        Assert.Equal("ProgressStep { Name = , Completed = 0, Total =  }", default(ProgressStep).ToString());
        Assert.Equal("  0  1:12", new ProgressLines(TextWriter.Null, null).Line(default, TimeSpan.FromSeconds(72), width: null));
    }

    [Fact]
    public void A_default_step_equals_one_with_an_empty_name()
    {
        ProgressStep[] same = [default, new("", 0), default(ProgressStep) with { Name = "" }, new ProgressStep("Chain 1", 0) with { Name = "" }, new(null!, 0)];

        Assert.All(same, step =>
        {
            Assert.True(step == default);
            Assert.Equal(default(ProgressStep).GetHashCode(), step.GetHashCode());
            Assert.Equal("", step.Name);
        });
        Assert.NotEqual(default, new ProgressStep("Chain 1", 0));
        Assert.NotEqual(default, new ProgressStep("", 1));
        Assert.NotEqual(default, new ProgressStep("", 0, 0));
    }

    [Fact]
    public void A_step_keeps_its_values_in_a_copy_and_in_its_parts()
    {
        var step = new ProgressStep("Chain 1", 2, 4);
        var (name, completed, total) = step;
        var copy = step with { Name = "Chain 2" };

        Assert.Equal(("Chain 1", 2L, 4L), (name, completed, total));
        Assert.Equal(new ProgressStep("Chain 1", 2, 4), step);
        Assert.Equal(new ProgressStep("Chain 2", 2, 4), copy);
        Assert.Equal("Chain 1", (step with { Completed = 3 }).Name);
        Assert.NotEqual(step, copy);
        Assert.Equal("ProgressStep { Name = Chain 1, Completed = 2, Total = 4 }", step.ToString());
    }
}
