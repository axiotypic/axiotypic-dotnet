// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.MachineLearning;

public sealed class ClassLabelsTests
{
    [Fact]
    public void TheDeclaredOrderGivesTheColumns()
    {
        var classes = new ClassLabels("B", "C", "A");
        Assert.Equal(3, classes.Count);
        Assert.Equal(["B", "C", "A"], classes);
        Assert.Equal("A", classes[2]);
        Assert.Equal(2, classes.IndexOf("A"));
        Assert.Equal(-1, classes.IndexOf("D"));
        Assert.Equal([2, 0, 0, 1], classes.EncodeTargets(["A", "B", "B", "C"]));
        Assert.Empty(classes.EncodeTargets([]));
        Assert.Equal("B, C, A", classes.ToString());
        Assert.Throws<ArgumentOutOfRangeException>("index", () => classes[3]);
        Assert.Throws<ArgumentOutOfRangeException>("index", () => classes[-1]);
        Assert.Throws<ArgumentNullException>("label", () => classes.IndexOf(null!));
    }

    [Fact]
    public void ADeclarationNeedsTwoDifferentLabels()
    {
        Assert.Throws<ArgumentNullException>("labels", () => new ClassLabels(null!));
        foreach (var labels in new string[][] { [], ["A"] })
        {
            Refuse(labels, "Declare at least two classes.");
        }

        Refuse(["A", "B", "C", "B"], "The classes at index 1 and 3 are both 'B'.");
        Refuse(["A", null!, null!], "The class at index 1 is null.");

        // A label cannot add a line to a log.
        Refuse(["A\nB", "A\nB"], "The classes at index 0 and 1 are both 'A\\u000aB'.");

        static void Refuse(string[] labels, string message)
        {
            var error = Assert.Throws<ArgumentException>(nameof(labels), () => new ClassLabels(labels));
            Assert.StartsWith(message, error.Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void LabelsDifferIfAnyCharacterDoes()
    {
        // The last two look the same, but one has a combining accent.
        var classes = new ClassLabels("a", "A", " a", "", "\u00e9", "e\u0301");
        Assert.Equal([0, 1, 2, 3, 4, 5], classes.EncodeTargets(["a", "A", " a", "", "\u00e9", "e\u0301"]));
    }

    [Fact]
    public void ALaterChangeToTheSourceHasNoEffect()
    {
        string[] labels = ["A", "B"];
        var classes = new ClassLabels(labels);
        labels[0] = "C";
        Assert.Equal(["A", "B"], classes);
        Assert.Equal(0, classes.IndexOf("A"));
    }

    [Fact]
    public void ListsAreEqualIfTheLabelsAndTheirOrderAre()
    {
        var classes = new ClassLabels("A", "B", "C");
        var same = new ClassLabels(classes);
        Assert.True(classes == same);
        Assert.False(classes != same);
        Assert.Equal(classes.GetHashCode(), same.GetHashCode());
        Assert.True(classes.Equals((object)same));
        foreach (var other in new[] { new ClassLabels("B", "A", "C"), new("A", "B"), new("A", "B", "c"), null })
        {
            Assert.True(classes != other);
            Assert.True(other != classes);
            Assert.False(classes.Equals(other));
        }

        Assert.False(classes.Equals((object)"A, B, C"));
        Assert.True((ClassLabels?)null == null);
    }

    [Fact]
    public void AnUnknownLabelIsReportedByItsRowOnly()
    {
        // A label can say something about a person, so an error does not repeat one that nobody declared.
        var classes = new ClassLabels("A", "B", "C");
        var unknown = Assert.Throws<ArgumentException>("targets", () => classes.EncodeTargets(["A", "private", "x"]));
        Assert.StartsWith("The label at row 1 is not one of the 3 declared classes.", unknown.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("private", unknown.Message, StringComparison.Ordinal);
        var missing = Assert.Throws<ArgumentException>("targets", () => classes.EncodeTargets(["A", "B", null!]));
        Assert.StartsWith("The label at row 2 is null.", missing.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void TheClassDeclaredFirstWinsATie()
    {
        // The rows tie B with C, all three, and A with C. In the last row, C is higher than B by one unit in the last place.
        double[] values = [0.2, 0.4, 0.4, 1.0 / 3, 1.0 / 3, 1.0 / 3, 0.5, 0, 0.5, 0.2, 0.4, Math.BitIncrement(0.4)];
        Assert.Equal(["B", "A", "A", "C"], new ClassLabels("A", "B", "C").PickLabels(Tensor.Create(values, [4, 3])));

        // The same probabilities with the columns in the order C, B, A.
        double[] reversed = [0.4, 0.4, 0.2, 1.0 / 3, 1.0 / 3, 1.0 / 3, 0.5, 0, 0.5, Math.BitIncrement(0.4), 0.4, 0.2];
        Assert.Equal(["C", "C", "C", "C"], new ClassLabels("C", "B", "A").PickLabels(Tensor.Create(reversed, [4, 3])));
    }

    [Fact]
    public void AMatrixCanBePartOfALargerOne()
    {
        double[] values = [9, 0.1, 0.9, 9, 9, 0.7, 0.3, 9, 9, 0.5, 0.5, 9];
        var part = Tensor.Create(values, [3, 4]).AsReadOnlyTensorSpan().Slice(..^0, 1..3);
        Assert.Equal(["B", "A", "A"], new ClassLabels("A", "B").PickLabels(part));
        Assert.Empty(new ClassLabels("A", "B").PickLabels(Tensor.Create<double>([], [0, 2])));
    }

    [Theory]
    [InlineData(0.5, 0.6)]
    [InlineData(0.5, 0.49)]
    [InlineData(-0.1, 1.1)]
    [InlineData(double.NaN, 1)]
    [InlineData(0, double.PositiveInfinity)]
    [InlineData(0, 0)]
    [InlineData(0.5, 0.50002)]
    public void ARowMustHoldProbabilitiesThatAddUpToOne(double first, double second)
    {
        var classes = new ClassLabels("A", "B");
        var error = Assert.Throws<ArgumentException>("probabilities",
            () => classes.PickLabels(Tensor.Create([0.5, 0.5, first, second], [2, 2])));
        Assert.StartsWith("Row 1 must have probabilities from 0 to 1 that add up to 1.", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void TheOrderOfTheClassesDoesNotDecideWhetherARowIsAccepted()
    {
        // The sum is 0.99999, which is at the limit. A plain sum gives 0.99999 in one order and 0.9999899999999999 in the
        // other.
        Assert.True(Accepts(0.1, 0.2, 0.69999));
        Assert.True(Accepts(0.1, 0.69999, 0.2));

        // Rows whose sum is a few units in the last place from the limit, on either side.
        var random = new Philox(1486);
        var accepted = 0;
        const int Rows = 500;
        for (var i = 0; i < Rows; i++)
        {
            double[] row = [.. Enumerable.Range(0, 6).Select(_ => random.NextDouble() / 6), 0];
            row[^1] = 1 + (i % 2 == 0 ? 1e-5 : -1e-5) - row.Sum() + random.NextInt32(-4, 5) * Math.ScaleB(1, -53);
            var expected = Accepts(row);
            accepted += expected ? 1 : 0;
            for (var order = 0; order < 10; order++)
            {
                random.Shuffle<double>(row);
                Assert.Equal(expected, Accepts(row));
            }
        }

        // The rows reach both sides.
        Assert.InRange(accepted, Rows / 10, Rows - Rows / 10);

        static bool Accepts(params double[] row)
        {
            var classes = new ClassLabels(row.Select((_, column) => $"class {column}"));
            try
            {
                return classes.PickLabels(Tensor.Create(row, [1, row.Length])).Length == 1;
            }
            catch (ArgumentException)
            {
                return false;
            }
        }
    }

    [Fact]
    public void RoundedProbabilitiesAreAccepted()
    {
        var classes = new ClassLabels("A", "B", "C");
        double single = 1f / 3;
        Assert.Equal(["A", "A"], classes.PickLabels(
            Tensor.Create([single, single, single, 0.333333, 0.333333, 0.333333], [2, 3])));

        // With 19 classes, each of these is one half of the last decimal too high.
        var many = new ClassLabels(Enumerable.Range(0, 19).Select(i => $"class {i}"));
        Assert.Equal(["class 0"], many.PickLabels(Tensor.Create([.. Enumerable.Repeat(1.0 / 19 + 5e-7, 19)], [1, 19])));
    }

    [Fact]
    public void AMatrixNeedsOneColumnPerClass()
    {
        var classes = new ClassLabels("A", "B", "C");
        Assert.Throws<ArgumentException>("probabilities", () => classes.PickLabels(Tensor.Create([0.5, 0.5], [1, 2])));
        Assert.Throws<ArgumentException>("probabilities", () => classes.PickLabels(Tensor.Create([1.0, 0, 0], [3])));
    }
}
