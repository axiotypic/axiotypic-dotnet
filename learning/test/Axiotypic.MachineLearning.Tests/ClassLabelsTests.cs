// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;

namespace Axiotypic.MachineLearning;

public sealed class ClassLabelsTests
{
    [Fact]
    public void TheDeclarationSetsTheOrder()
    {
        var classes = new ClassLabels("low", "medium", "high");
        Assert.Equal(3, classes.Count);
        Assert.Equal(["low", "medium", "high"], classes.Labels);
        Assert.Equal([1, 0, 2, 1], classes.EncodeTargets(["medium", "low", "high", "medium"]));
        Assert.Equal(2, classes.IndexOf("high"));
        Assert.Equal("low, medium, high", classes.ToString());

        // Labels match exactly.
        Assert.Equal(-1, classes.IndexOf("High"));
        Assert.Equal(-1, classes.IndexOf("high "));
        Assert.Throws<ArgumentNullException>("label", () => classes.IndexOf(null!));
    }

    [Fact]
    public void EncodingKeepsThePositionsOfClassesWithoutRows()
    {
        var classes = new ClassLabels("A", "B", "C");
        Assert.Equal([2, 2], classes.EncodeTargets(["C", "C"]));
        Assert.Empty(classes.EncodeTargets([]));
    }

    [Fact]
    public void TheClassesDoNotChangeWithTheArrayThatDeclaredThem()
    {
        string[] labels = ["A", "B"];
        var classes = new ClassLabels(labels);
        labels[0] = "Z";
        Assert.Equal(["A", "B"], classes.Labels);
        Assert.Equal(0, classes.IndexOf("A"));
    }

    [Fact]
    public void EqualityUsesTheLabelsAndTheirOrder()
    {
        var classes = new ClassLabels("A", "B", "C");
        Assert.Equal(classes, new ClassLabels("A", "B", "C"));
        Assert.True(classes == new ClassLabels("A", "B", "C"));
        Assert.Equal(classes.GetHashCode(), new ClassLabels("A", "B", "C").GetHashCode());
        Assert.NotEqual(classes, new ClassLabels("A", "C", "B"));
        Assert.NotEqual(classes, new ClassLabels("A", "B"));
        Assert.NotEqual(classes, new ClassLabels("A", "B", "c"));
        ClassLabels? none = null;
        Assert.NotEqual(none, classes);
    }

    [Fact]
    public void ADeclarationNeedsTwoDifferentLabels()
    {
        Assert.Throws<ArgumentNullException>("labels", () => new ClassLabels(null!));
        Assert.Throws<ArgumentException>("labels", () => new ClassLabels());
        Assert.Throws<ArgumentException>("labels", () => new ClassLabels("A"));
        var blank = Assert.Throws<ArgumentException>("labels", () => new ClassLabels("A", " "));
        Assert.StartsWith("The class at position 1 has no label.", blank.Message, StringComparison.Ordinal);
        Assert.Throws<ArgumentException>("labels", () => new ClassLabels(null!, "A"));
        var repeated = Assert.Throws<ArgumentException>("labels", () => new ClassLabels("A", "B", "C", "B"));
        Assert.StartsWith("The classes at positions 1 and 3 have the same label, 'B'.", repeated.Message,
            StringComparison.Ordinal);

        // These are different labels, although they look alike.
        Assert.Equal(2, new ClassLabels("é", "e\u0301").Count);
    }

    [Fact]
    public void ALabelOutsideTheDeclarationIsFoundByItsRow()
    {
        var classes = new ClassLabels("A", "B");
        var unknown = Assert.Throws<ArgumentException>("targets", () => classes.EncodeTargets(["A", "private"]));
        Assert.StartsWith("The label at row 1 is not one of the declared classes.", unknown.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("private", unknown.Message, StringComparison.Ordinal);
        var missing = Assert.Throws<ArgumentException>("targets", () => classes.EncodeTargets(["A", "B", null!]));
        Assert.StartsWith("The label at row 2 is null.", missing.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AShortenedLabelInAMessageHasItsPosition()
    {
        // A message shows at most 64 characters of a label, so the last two look the same in it.
        var start = new string('x', 64);
        var classes = new ClassLabels("A", start, start + "B", start + "C");
        string Missing(params string[] present)
        {
            var error = Assert.Throws<ArgumentException>("targets", () => Classifiers.ClassShares(classes)
                .Fit(Tensor.Create(new double[present.Length], [present.Length, 1]), present,
                    cancellationToken: TestContext.Current.CancellationToken));
            return error.Message;
        }

        Assert.Contains($"no example of class '{start}...' at position 2.", Missing("A", start, start + "C"),
            StringComparison.Ordinal);
        Assert.Contains($"no example of class '{start}...' at position 3.", Missing("A", start, start + "B"),
            StringComparison.Ordinal);

        // A label that is shown in full needs no position.
        Assert.Contains($"no example of classes '{start}', '{start}...' at position 2, '{start}...' at position 3.",
            Missing("A", "A"), StringComparison.Ordinal);
    }
}
