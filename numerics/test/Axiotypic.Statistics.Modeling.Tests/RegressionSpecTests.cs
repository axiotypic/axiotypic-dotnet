// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.DataFrames;
using Axiotypic.Numerics;
using Axiotypic.Statistics.Modeling.Reference;

namespace Axiotypic.Statistics.Modeling;

public sealed class RegressionSpecTests
{
    [Fact]
    public void PredictionUsesTheTrainingSchemaAndRequiresFreshOffsets()
    {
        var design = GaussianDesign();
        var data = GaussianExample.Y.ToArray();
        var shifts = new[] { 1, 2, 3 };
        var values = new[] { 1d, 2 };
        var response = Response.Gaussian(data);
        var offset = Offset.Fixed(shifts);
        var beta = design.Schema.BindCoefficients(values);
        var spec = new RegressionSpec(design, response, Link.Identity, offset);
        Array.Fill(data, -1);
        Array.Fill(shifts, -1);
        Array.Fill(values, -1);
        Assert.Equal(GaussianExample.Y.ToArray(), response.Values.ToArray());
        Assert.Equal(Family.Gaussian, spec.Response.Family);
        Assert.Equal(3, spec.Response.Count);
        Assert.Equal([1, 2, 3], offset.Values.ToArray());
        Assert.Equal([1, 2], beta.AsReadOnlySpan().ToArray());
        Assert.Equal([0, 3, 6], spec.LinearPredictor(beta));
        Assert.Equal(-2, spec.InverseLink(-2));
        Assert.Equal([0, 3, 6], spec.PredictMean(beta));

        ReadOnlyDataFrame frame = [ReadOnlySeries.Create([2d], name: "x")];
        var rows = design.Schema.Transform(frame);
        Assert.Throws<ArgumentException>("offset", () => spec.LinearPredictor(rows, beta));
        Assert.Equal([8], spec.LinearPredictor(rows, beta, Offset.Fixed([3d])));
        Assert.Throws<ArgumentException>(() => spec.PredictMean(rows, beta));
        Assert.Throws<ArgumentException>(() => spec.PredictMean(design, beta));
        Assert.Throws<ArgumentException>(() => spec.PredictMean(rows, beta, offset));
        Assert.Equal([8], spec.PredictMean(rows, beta, Offset.Fixed([3d])));
        var noOffset = new RegressionSpec(design, response, Link.Identity);
        Assert.Equal([5], noOffset.PredictMean(rows, beta));
        Assert.Throws<ArgumentException>("offset", () => noOffset.PredictMean(rows, beta, Offset.Fixed([100d])));
        Assert.Equal([6], noOffset.PredictMean(rows, design.Schema.BindCoefficients(GaussianExample.LeastSquares)));
    }

    [Fact]
    public void ASwitchOverEachKindOfResponseNeedsNoOtherArm()
    {
        Response[] responses = [Response.Gaussian([1d]), Response.Binomial([1], 2), Response.Poisson([1])];
        Assert.Equal(responses.Select(response => response.Family), responses.Select(FamilyOf));

        // The build fails if the compiler finds this switch incomplete.
        static Family FamilyOf(Response response) => response switch
        {
            GaussianResponse => Family.Gaussian,
            BinomialResponse => Family.Binomial,
            PoissonResponse => Family.Poisson,
        };
    }

    [Fact]
    public void MissingValuesAreRecordedWithoutDroppingOrReorderingRows()
    {
        NaInt<int>[] y = [1, NaInt<int>.Na, 3];
        var response = Response.Gaussian(Series.Create(y, name: "score"));
        var offset = Offset.Fixed(ReadOnlySeries.Create([double.NaN, 0, 2], name: "baseline"));
        var design = new DesignMatrixBuilder().Continuous("x", new[] { 1d, 2, double.NaN }).Build();
        var spec = new RegressionSpec(design, response, Link.Identity, offset);
        Assert.True(double.IsNaN(response.Values[1]));
        Assert.Contains(new MissingObservation("x", 2), spec.Missing);
        Assert.Contains(new MissingObservation("score", 1), spec.Missing);
        Assert.Contains(new MissingObservation("baseline", 0), spec.Missing);
        var beta = design.Schema.BindCoefficients([2]);
        var means = spec.PredictMean(beta);
        Assert.Equal(means, spec.LinearPredictor(beta));
        Assert.True(double.IsNaN(spec.InverseLink(double.NaN)));
        Assert.True(double.IsNaN(means[0]));
        Assert.Equal(4, means[1]);
        Assert.True(double.IsNaN(means[2]));
    }

    [Fact]
    public void OpposingOverflowsAreNotMissingObservations()
    {
        var design = new DesignMatrixBuilder()
            .Continuous("x", new[] { 1e308 }).Continuous("z", new[] { 1e308 }).Build();
        var spec = new RegressionSpec(design, Response.Gaussian([0d]), Link.Identity);
        var beta = design.Schema.BindCoefficients([2, -2]);
        Assert.Throws<OverflowException>(() => spec.LinearPredictor(beta));
        Assert.Throws<OverflowException>(() => spec.PredictMean(beta));
        Assert.Throws<OverflowException>(() => spec.PredictMean(design.Schema.BindCoefficients([2, 2])));
        var missing = new RegressionSpec(design, spec.Response, spec.Link, Offset.Fixed([double.NaN]));
        Assert.True(double.IsNaN(missing.PredictMean(beta)[0]));
    }

    [Fact]
    public void NestedModelsPreserveTheOriginalSampleEvenWhenMissingTermsAreRemoved()
    {
        var design = new DesignMatrixBuilder().Intercept()
            .Continuous("x", new[] { 1d, 2, double.NaN, 4 })
            .Continuous("z", new[] { 4, 3, 2, 1 }).Build();
        var full = new RegressionSpec(design, Response.Gaussian([1d, 2, 3, 4]), Link.Identity);
        var reduced = full.Without(design.Schema.Term("x"));
        Assert.Empty(reduced.Design.Missing);
        Assert.Equal([new MissingObservation("x", 2)], reduced.Missing);
        var intercept = reduced.Without(reduced.Design.Schema.Term("z"));
        Assert.Equal(full.Missing, intercept.Missing);
        Assert.Equal(4, intercept.Design.RowCount);
    }

    [Fact]
    public void RemovingATermKeepsTheMissingValuesOfTheOtherInputs()
    {
        var design = new DesignMatrixBuilder().Intercept().Continuous("x", [1, double.NaN, 3]).Continuous("z", [double.NaN, 2, 1])
            .Interaction("x", "z").Build();
        var full = new RegressionSpec(design, Response.Gaussian([1, 2, 3]), Link.Identity);
        var additive = full.Without(design.Schema.Interaction("x", "z"));
        Assert.Equal(design.Missing, additive.Design.Missing);
        var schema = additive.Design.Schema;
        Assert.Equal([new MissingObservation("z", 0)], additive.Without(schema.Term("x")).Design.Missing);
        Assert.Equal(design.Missing, additive.Without(schema.Terms[0]).Design.Missing);
    }

    [Fact]
    public void MissingCoordinateNamesMustBeUnambiguous()
    {
        var design = GaussianDesign();
        var x = ReadOnlySeries.Create([1d, 2, 3], name: "x");
        var y = ReadOnlySeries.Create([1d, 2, 3], name: "y");
        Assert.Throws<ArgumentException>("response", () => new RegressionSpec(design, Response.Gaussian(x), Link.Identity));
        Assert.Throws<ArgumentException>("offset", () =>
            new RegressionSpec(design, Response.Gaussian(y), Link.Identity, Offset.Fixed(x)));
        Assert.Throws<ArgumentException>("offset", () =>
            new RegressionSpec(design, Response.Gaussian(y), Link.Identity, Offset.Fixed(y)));
    }

    [Fact]
    public void InvalidValuesAndShapesAreRejectedAtBinding()
    {
        var design = GaussianDesign();
        var y = Response.Gaussian(GaussianExample.Y);
        Assert.Throws<ArgumentException>(() => new RegressionSpec(design, Response.Gaussian([1d]), Link.Identity));
        Assert.Throws<ArgumentException>(() => new RegressionSpec(design, y, (Link)99));
        Assert.Throws<ArgumentException>(() => new RegressionSpec(design, y, Link.Identity, Offset.Fixed([0d])));
        Assert.Throws<ArgumentException>(() => Response.Gaussian([double.PositiveInfinity]));
        Assert.Throws<ArgumentException>(() => Offset.Fixed([double.NegativeInfinity]));
        Assert.Throws<ArgumentOutOfRangeException>(() => Response.Gaussian([]));
        Assert.Throws<ArgumentOutOfRangeException>(() => Offset.Fixed([]));
        var categories = Series.Create([1, 2], categories: new CategorySet<int>([1, 2]));
        Assert.Throws<ArgumentException>(() => Response.Gaussian(categories));
        Assert.Throws<ArgumentException>(() => Offset.Fixed(categories));
        Assert.Throws<ArgumentException>(() => design.Schema.BindCoefficients([1]));
        Assert.Throws<ArgumentException>(() => design.Schema.BindCoefficients([1, double.NaN]));
    }

    [Fact]
    public void TermsDifferencesAndStackedHypothesesMatchTheGroupExample()
    {
        var design = Groups();
        var schema = design.Schema;
        var beta = schema.BindCoefficients(GroupExample.Beta);
        var interaction = Contrast.ForTerm(schema.Interaction("age", "group"));
        Assert.Equal([0.5, -0.25], interaction.Evaluate(beta));
        Assert.Equal([0, 0], interaction.EqualTo().Target.ToArray());
        Assert.Equal(1, interaction.AsTensorSpan()[1, 5]);
        var first = Contrast.ForColumn(schema.Columns[4]);
        var second = Contrast.ForColumn(schema.Columns[5]);
        var stack = Contrast.Stack(second, first);
        Assert.Equal([-0.25, 0.5], stack.Evaluate(beta));
        Assert.Equal([schema.Columns[5].DisplayName, schema.Columns[4].DisplayName], stack.Labels);

        var age10 = Contrast.Difference(design, first: 4, second: 1);
        var age12 = Contrast.Difference(design, first: 5, second: 2, label: "B minus A");
        Assert.Equal([0, 0, 1, 0, 0, 0], age10.RowSpan(0).ToArray());
        Assert.Equal(GroupExample.Contrast.ToArray(), age12.RowSpan(0).ToArray());
        Assert.Equal("B minus A", Assert.Single(age12.Labels));
        Assert.Equal([1, 2], Contrast.Stack(age10, age12).Evaluate(beta));
        var weights = GroupExample.Contrast.ToArray();
        var linear = Contrast.Linear(schema, weights);
        var target = new[] { 1.5 };
        var hypothesis = linear.EqualTo(target);
        Array.Clear(weights);
        Array.Clear(target);
        Assert.Equal(1.5, hypothesis.Target[0]);
        Assert.Equal([2], hypothesis.Contrast.Evaluate(beta));

        var shifts = new double[9];
        shifts[5] = 3;
        shifts[2] = 0.5;
        var spec = new RegressionSpec(design, Response.Gaussian(new double[9]), Link.Identity, Offset.Fixed(shifts));
        var means = spec.PredictMean(beta);
        Assert.Equal(4.5, means[5] - means[2]);
        Assert.Equal([2], age12.Evaluate(beta));
    }

    [Fact]
    public void CovarianceUsesCrossTermsAndStridedStorage()
    {
        var design = Groups();
        var difference = Contrast.Difference(design, 5, 2);
        var stack = Contrast.Stack(difference, Contrast.ForColumn(design.Schema.Columns[4]));
        var buffer = new double[48];
        buffer[6] = double.NaN;
        var covariance = new TensorSpan<double>(buffer, [6, 6], [8, 1]);
        for (var i = 0; i < 6; i++)
        {
            covariance[i, i] = 1;
        }

        double[] result = [-1, -1, -1, -1, -1, -1];
        var destination = new TensorSpan<double>(result, [2, 2], [1, 3]);
        stack.TransformCovariance(covariance, destination);
        Assert.Equal([5, 2, -1, 2, 1, -1], result);
        covariance[2, 4] = covariance[4, 2] = 0.25;
        stack.TransformCovariance(covariance, destination);
        Assert.Equal([6, 2.25, -1, 2.25, 1, -1], result);
        Assert.Throws<ArgumentException>(() => stack.TransformCovariance(buffer, result));
        buffer[5] = double.PositiveInfinity;
        Assert.Throws<ArgumentException>("covariance",
            () => stack.TransformCovariance(new(buffer, [6, 6], [8, 1]), new(result, [2, 2], [1, 3])));
    }

    [Fact]
    public void CovarianceMatchesTheDefinitionInEveryLayout()
    {
        // The matrix is not symmetric, so that an exchange of its rows and columns changes the answer.
        const int Size = 6;
        var design = Groups();
        double[][] weights = [[0, 0, 1, 0, 0, 0], [0.5, 0, -2, 0, 0, 3], [1, 2, 3, 4, 5, 6]];
        var contrast = Contrast.Stack([.. weights.Select(row => Contrast.Linear(design.Schema, row))]);
        foreach (var (rowStride, columnStride) in new[] { (6, 1), (8, 1), (1, 6), (14, 2) })
        {
            var storage = new double[90];
            var covariance = new TensorSpan<double>(storage, [Size, Size], [rowStride, columnStride]);
            var expected = new double[weights.Length * weights.Length];
            for (var k = 0; k < Size; k++)
            {
                for (var l = 0; l < Size; l++)
                {
                    // Small integers, so that every sum is exact.
                    var value = (((k * 7) + (l * l * 5)) % 11) - 5;
                    covariance[k, l] = value;
                    for (var i = 0; i < expected.Length; i++)
                    {
                        expected[i] += weights[i / weights.Length][k] * value * weights[i % weights.Length][l];
                    }
                }
            }

            // The destination can be part of the input.
            contrast.TransformCovariance(covariance, new TensorSpan<double>(storage, [weights.Length, weights.Length]));
            Assert.Equal(expected, storage[..expected.Length]);
        }

        // An entry without a weight must be finite too.
        var invalid = new double[Size * Size];
        invalid[0] = double.PositiveInfinity;
        Assert.Throws<ArgumentException>("covariance", () => Contrast.ForColumn(design.Schema.Columns[2])
            .TransformCovariance(new ReadOnlyTensorSpan<double>(invalid, [Size, Size]), new double[1].AsTensorSpan([1, 1])));
    }

    [Fact]
    public void SchemaIdentityAndFiniteRestrictionsAreMandatory()
    {
        var design = GaussianDesign();
        var schema = design.Schema;
        var spec = new RegressionSpec(design, Response.Gaussian(GaussianExample.Y), Link.Identity);
        var other = GaussianDesign();
        var beta = other.Schema.BindCoefficients([1, 2]);
        var row = Contrast.ForColumn(schema.Columns[0]);
        Assert.Throws<ArgumentNullException>("coefficients", () => spec.LinearPredictor(null!));
        Assert.Throws<ArgumentException>("coefficients", () => spec.LinearPredictor(beta));
        Assert.Throws<ArgumentException>("rows", () => spec.LinearPredictor(other, schema.BindCoefficients([1, 2])));
        Assert.Throws<ArgumentException>(() => spec.PredictMean(beta));
        Assert.Throws<ArgumentException>(() => spec.PredictMean(other, schema.BindCoefficients([1, 2])));
        Assert.Throws<ArgumentException>(() => row.Evaluate(beta));
        Assert.Throws<ArgumentException>(() => Contrast.Stack());
        Assert.Throws<ArgumentException>(() => Contrast.Stack(row, Contrast.ForColumn(other.Schema.Columns[0])));
        Assert.Throws<ArgumentException>(() => Contrast.Stack(Contrast.Stack(row, row)));
        Assert.Throws<ArgumentException>(() => Contrast.Linear(schema, [1]));
        Assert.Throws<ArgumentException>(() => Contrast.Linear(schema, [1, double.NaN]));
        Assert.Throws<ArgumentException>(() => row.EqualTo([1, 2]));
        Assert.Throws<ArgumentException>(() => row.EqualTo([double.NegativeInfinity]));
        Assert.Throws<ArgumentOutOfRangeException>(() => Contrast.Difference(design, 3, 0));
        Assert.Equal([1, 1], Contrast.Stack(row, row).Evaluate(schema.BindCoefficients([1, 0])));
    }

    [Fact]
    public void ReductionsProjectTheOriginalColumnsAndKeepTrainingMetadata()
    {
        var design = Groups();
        var schema = design.Schema;
        var spec = new RegressionSpec(design, Response.Gaussian(new double[9]), Link.Identity, Offset.Fixed(new double[9]));
        Assert.Throws<ArgumentException>(() => spec.Without(schema.Term("age")));
        Assert.Throws<ArgumentException>(() => spec.Without(Groups().Schema.Terms[0]));
        var additive = spec.Without(schema.Interaction("age", "group"));
        Assert.Equal([0, 1, 2, 3], additive.FullColumnIndices);
        for (var i = 0; i < design.RowCount; i++)
        {
            Assert.Equal(design.RowSpan(i)[..4].ToArray(), additive.Design.RowSpan(i).ToArray());
        }

        var reduced = additive.Without(additive.Design.Schema.Term("age"));
        Assert.Equal([0, 2, 3], reduced.FullColumnIndices);
        Assert.Same(spec.Response, reduced.Response);
        Assert.Same(spec.Offset, reduced.Offset);
        Assert.Same(schema.Inputs[1], reduced.Design.Schema.Inputs[0]);
        ReadOnlyDataFrame newData = [ReadOnlySeries.Create(["C", "B"], name: "group")];
        var predicted = reduced.Design.Schema.Transform(newData);
        Assert.Equal([1, 0, 1], predicted.RowSpan(0).ToArray());
        Assert.Equal([1, 1, 0], predicted.RowSpan(1).ToArray());
        var intercept = reduced.Without(reduced.Design.Schema.Term("group"));
        Assert.Equal([0], intercept.FullColumnIndices);
        Assert.Throws<ArgumentException>(() => intercept.Without(intercept.Design.Schema.Terms[0]));
    }

    private static DesignMatrix GaussianDesign() =>
        new DesignMatrixBuilder().Intercept().Continuous("x", GaussianExample.X).Build();

    private static DesignMatrix Groups() =>
        new DesignMatrixBuilder().Intercept()
            .Continuous("age", GroupExample.Ages, Center.Mean)
            .Categorical("group", GroupExample.Groups.ToArray().Select(c => c.ToString()).ToArray(), ["A", "B", "C"])
            .Interaction("age", "group").Build();

    [Fact]
    public void ABlockOfPredictorsUsesItsOwnRowsAndReportsTheirPosition()
    {
        var design = new DesignMatrixBuilder().Intercept().Continuous("x", [1d, 2, 3, 4, 1e10]).Build();
        var coefficients = design.Schema.BindCoefficients([10d, 2]);
        var block = new double[2];
        RegressionSpec.LinearPredictorInto(design, coefficients, 2, block);
        Assert.Equal([16d, 18], block);

        var steep = design.Schema.BindCoefficients([0d, 1e300]);
        var error = Assert.Throws<OverflowException>(() => RegressionSpec.LinearPredictorInto(design, steep, 3, block));
        Assert.Equal("The predictor overflowed at row 4.", error.Message);
    }
}
