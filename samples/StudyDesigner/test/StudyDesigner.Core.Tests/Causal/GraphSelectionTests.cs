// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using static StudyDesigner.Core.Causal.CausalExamples;

namespace StudyDesigner.Core.Causal;

public class GraphSelectionTests
{
    [Fact]
    public void Selection_FollowsTheGraph()
    {
        var smaller = Tutored.Graph.Remove(Practice);

        Assert.Equal(GraphSelection.None, GraphSelection.Variable(Practice).In(smaller));
        Assert.Equal(GraphSelection.Variable(Grade), GraphSelection.Variable(Grade).In(smaller));
        Assert.Equal(GraphSelection.None, GraphSelection.Arrow(Tutoring, Practice).In(smaller));
        Assert.Equal(GraphSelection.None, GraphSelection.Arrow(Score, Tutoring).In(smaller));
        Assert.Equal(GraphSelection.Arrow(Tutoring, Score), GraphSelection.Arrow(Tutoring, Score).In(smaller));
        Assert.Equal(GraphSelection.NewArrow(Grade, null), GraphSelection.NewArrow(Grade, Practice).In(smaller));
        Assert.Equal(GraphSelection.None, GraphSelection.None.In(smaller));
    }
}
