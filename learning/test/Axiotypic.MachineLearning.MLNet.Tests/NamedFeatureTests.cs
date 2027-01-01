// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Microsoft.ML;
using Microsoft.ML.Data;

namespace Axiotypic.MachineLearning.MLNet;

/// <summary>Two slots that change places keep the width, so only their names can show it.</summary>
/// <remarks>The rows lie on <c>y = 1 + 2 km + 3 parcels</c>, so the scores follow by hand.</remarks>
public sealed class NamedFeatureTests
{
    private static readonly string[] s_names = ["km", "parcels"];

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static IDataView Train =>
        DataViews.FromMatrix(Tensor.Create<double>([0, 0, 1, 0, 0, 1, 1, 1], [4, 2]), [1, 3, 4, 6], s_names);

    private static OrdinaryLeastSquaresRegressionModel Model => Regressors.OrdinaryLeastSquares().Fit(Train, cancellationToken: Token);

    [Fact]
    public void MatchingNamesGiveTheScoresOfTheModelAlone()
    {
        var named = Model.WithFeatureNames(Train);
        var query = Query([5, 2], s_names);

        Assert.Equal(s_names, named.FeatureNames);
        Assert.Equal(17, Assert.Single(named.Predict(query, cancellationToken: Token)), 1e-9);
        Assert.Equal(named.Model.Predict(query, cancellationToken: Token), named.Predict(query, cancellationToken: Token));
        Assert.Equal(17, Assert.Single(Example.Column<float>(new ScoredDataView(query, named), "Score")), 1e-5f);
        Assert.Equal(17, Assert.Single(named.Predict(Tensor.Create<double>([5, 2], [1, 2]))), 1e-9);
    }

    [Fact]
    public void SwappedSlotsAreRefusedBeforeTheFirstRow()
    {
        var named = Model.WithFeatureNames(Train);
        var stage = new FittedRegressionStage(named);
        var swapped = new ArrayDataView(1, [Unreadable("parcels", "km")]);

        Refuse(() => named.Predict(swapped, cancellationToken: Token));
        Refuse(() => new ScoredDataView(swapped, named));
        Refuse(() => stage.Transform(swapped));
        Refuse(() => stage.GetOutputSchema(swapped.Schema));
        Refuse(() => stage.GetRowToRowMapper(swapped.Schema));

        // By position, the swap gives a plausible score that is wrong: 1 + 2 * 2 + 3 * 5.
        Assert.Equal(20, Assert.Single(Model.Predict(Query([2, 5], ["parcels", "km"]), cancellationToken: Token)), 1e-9);

        static void Refuse(Func<object?> action)
        {
            var error = Assert.Throws<ArgumentException>("features", action);
            Assert.Contains("Slot 0 of column 'Features' is named 'parcels'", error.Message, StringComparison.Ordinal);
            Assert.Contains("'km'", error.Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void AModelWithoutNamesUsesSlotsByPosition()
    {
        foreach (var names in (string[]?[])[null, s_names, ["parcels", "km"], ["", ""], ["km", "km"]])
        {
            var query = Query([5, 2], names);
            Assert.Equal(17, Assert.Single(Model.Predict(query, cancellationToken: Token)), 1e-9);
            Assert.Equal(17, Assert.Single(Example.Column<float>(new ScoredDataView(query, Model), "Score")), 1e-5f);
        }
    }

    [Fact]
    public void ANamedModelRefusesMissingAndOtherNames()
    {
        var named = Model.WithFeatureNames(Train);

        foreach (var names in (string[]?[])[null, ["km", ""], ["km", "km"], ["km", "Parcels"]])
        {
            Assert.Throws<ArgumentException>("features", () => named.Predict(Query([5, 2], names), cancellationToken: Token));
        }

        // The width comes first, because a name cannot correct it.
        var wide = DataViews.FromMatrix(Tensor.Create<double>([5, 2, 1], [1, 3]), featureNames: ["km", "parcels", "x"]);
        var error = Assert.Throws<ArgumentException>("features", () => named.Predict(wide, cancellationToken: Token));
        Assert.Contains("has 3", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void NamesMustIdentifyEachFeature()
    {
        var model = Model;
        Assert.Throws<ArgumentNullException>("model", () => new NamedRegressionModel(null!, s_names));
        Assert.Throws<ArgumentNullException>("featureNames", () => new NamedRegressionModel(model, null!));
        foreach (var names in (string[][])[["km"], ["km", "parcels", "x"], ["km", "km"], ["", "km"], ["km", null!]])
        {
            Assert.Throws<ArgumentException>("featureNames", () => new NamedRegressionModel(model, names));
        }

        Assert.Throws<ArgumentNullException>("model", () => DataViews.WithFeatureNames(null!, Train));
        Assert.Throws<ArgumentNullException>("view", () => model.WithFeatureNames(null!));
        foreach (var names in (string[]?[])[null, ["km", "km"], ["", "km"]])
        {
            Assert.Throws<ArgumentException>("features", () => model.WithFeatureNames(Query([5, 2], names)));
        }

        Assert.Throws<ArgumentException>("features", () => Example.Pipeline.WithFeatureNames(Train));
    }

    [Fact]
    public void BindingAgainCannotChangeTheOrder()
    {
        var named = Model.WithFeatureNames(Train);
        var swapped = Query([2, 5], ["parcels", "km"]);

        // With only the new names, the swapped view would pass the check and score 20 by position.
        var error = Assert.Throws<ArgumentException>("features", () => named.WithFeatureNames(swapped));
        Assert.Contains("Feature 0 is already bound to the name 'km'", error.Message, StringComparison.Ordinal);
        Assert.Throws<ArgumentException>("featureNames", () => new NamedRegressionModel(named, ["parcels", "km"]));
        Assert.Throws<ArgumentException>("featureNames", () => new NamedRegressionModel(named, ["km", "Parcels"]));
    }

    [Fact]
    public void BindingAgainToTheSameNamesKeepsThePositionalModel()
    {
        var model = Model;
        var named = model.WithFeatureNames(Train);

        foreach (var again in (NamedRegressionModel[])[named.WithFeatureNames(Train), new NamedRegressionModel(named, s_names)])
        {
            Assert.Same(model, again.Model);
            Assert.Equal(s_names, again.FeatureNames);
            Assert.Equal(17, Assert.Single(again.Model.Predict(Query([5, 2], null), cancellationToken: Token)), 1e-9);
        }
    }

    [Fact]
    public void ANamedModelOwnsItsNames()
    {
        string[] names = [.. s_names];
        var named = new NamedRegressionModel(Model, names);
        names[0] = "changed";

        Assert.Equal(s_names, named.FeatureNames);
    }

    [Fact]
    public void AStageCanBindTheNamesThatMLNetGives()
    {
        var context = new MLContext(seed: 1);
        var rows = context.Data.LoadFromEnumerable([new Trip(0, 0, 1), new Trip(1, 0, 3), new Trip(0, 1, 4), new Trip(1, 1, 6)]);
        var regressor = Regressors.OrdinaryLeastSquares();
        var prepare = context.Transforms.Concatenate("Features", nameof(Trip.Km), nameof(Trip.Parcels));
        var swapped = context.Transforms.Concatenate("Features", nameof(Trip.Parcels), nameof(Trip.Km)).Fit(rows).Transform(rows);
        var training = prepare.Fit(rows).Transform(rows);

        var bound = new RegressionStage<OrdinaryLeastSquaresRegressionModel>(regressor, bindFeatureNames: true).Fit(training);
        var named = Assert.IsType<NamedRegressionModel>(bound.Model);
        Assert.Equal(["Km", "Parcels"], named.FeatureNames);
        Assert.IsType<OrdinaryLeastSquaresRegressionModel>(named.Model);
        Assert.Equal([1f, 3f, 4f, 6f], Example.Column<float>(bound.Transform(training), "Score").Select(score => MathF.Round(score, 4)));
        Assert.Throws<ArgumentException>("features", () => bound.Transform(swapped));

        var positional = new RegressionStage<OrdinaryLeastSquaresRegressionModel>(regressor).Fit(training);
        Assert.IsType<OrdinaryLeastSquaresRegressionModel>(positional.Model);
        Assert.Equal([1f, 4f, 3f, 6f], Example.Column<float>(positional.Transform(swapped), "Score").Select(score => MathF.Round(score, 4)));

        // One row at a time, the schema comes from the steps before the stage.
        var chain = prepare.Append(new RegressionStage<OrdinaryLeastSquaresRegressionModel>(regressor, bindFeatureNames: true)).Fit(rows);
        using var engine = context.Model.CreatePredictionEngine<Trip, Scored>(chain);
        Assert.Equal(17, engine.Predict(new Trip(5, 2, 0)).Score, 1e-4f);
    }

    [Fact]
    public void AStageChecksTheNamesBeforeTraining()
    {
        var stage = new RegressionStage<OrdinaryLeastSquaresRegressionModel>(Regressors.OrdinaryLeastSquares(), bindFeatureNames: true);
        var label = ArrayColumn.Create("Label", NumberDataViewType.Double, (int _, ref double value) => value = 0);

        Assert.Throws<ArgumentException>("features", () => stage.Fit(new ArrayDataView(1, [Unreadable("km", "km"), label])));
        Assert.Throws<ArgumentException>("features", () => stage.Fit(new ArrayDataView(1, [Unreadable(), label])));
        Assert.Throws<ArgumentNullException>("input", () => stage.Fit(null!));
    }

    [Fact]
    public void AStageThatBindsNamesNeedsThemInTheShape()
    {
        var context = new MLContext(seed: 1);
        var regressor = Regressors.OrdinaryLeastSquares();
        var stage = new RegressionStage<OrdinaryLeastSquaresRegressionModel>(regressor, bindFeatureNames: true);

        // A mapping without inputs has the shape of its output class, which cannot name its slots.
        var unnamed = ShapeOf<UnnamedFeatures>();
        var error = Assert.Throws<ArgumentException>("inputSchema", () => stage.GetOutputSchema(unnamed));
        Assert.Contains("'Features' has no slot names", error.Message, StringComparison.Ordinal);
        Assert.Contains("Score", new RegressionStage<OrdinaryLeastSquaresRegressionModel>(regressor).GetOutputSchema(unnamed)
            .Select(column => column.Name));

        var named = context.Transforms.Concatenate("Features", nameof(Trip.Km), nameof(Trip.Parcels)).GetOutputSchema(ShapeOf<Trip>());
        Assert.Contains("Score", stage.GetOutputSchema(named).Select(column => column.Name));

        SchemaShape ShapeOf<T>() where T : class, new() => context.Transforms
            .CustomMapping<object, T>((_, _) => { }, contractName: null).GetOutputSchema(new SchemaShape([]));
    }

    private static IDataView Query(double[] row, string[]? names) =>
        DataViews.FromMatrix(Tensor.Create(row, [1, row.Length]), featureNames: names);

    /// <summary>A column of two slots that throws if anything reads a row.</summary>
    private static ArrayColumn Unreadable(params string[] names)
    {
        var annotations = new DataViewSchema.Annotations.Builder();
        if (names.Length > 0)
        {
            DataViews.AddNames(annotations, "SlotNames", names);
        }

        return ArrayColumn.Create("Features", new VectorDataViewType(NumberDataViewType.Double, 2),
            (int _, ref VBuffer<double> _) => throw new InvalidOperationException(), annotations.ToAnnotations());
    }

    private sealed class Trip(float km, float parcels, float label)
    {
        public Trip() : this(0, 0, 0)
        {
        }

        public float Km { get; set; } = km;

        public float Parcels { get; set; } = parcels;

        public float Label { get; set; } = label;
    }

    private sealed class UnnamedFeatures
    {
        [VectorType(2)]
        public double[] Features { get; set; } = [];

        public double Label { get; set; }
    }

    private sealed class Scored
    {
        public float Score { get; set; }
    }
}
