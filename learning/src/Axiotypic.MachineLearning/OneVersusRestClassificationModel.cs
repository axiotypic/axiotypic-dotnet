// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using System.Runtime.InteropServices;

namespace Axiotypic.MachineLearning;

/// <summary>A fitted classifier for several classes, made of one model with two labels per class.</summary>
/// <remarks>
/// <para>The model of a class gives the probability that a row is in that class and not in another. For a row, these
/// separate probabilities need not add up to 1, because the models do not know about each other. So this divides each
/// one by their total. Separate probabilities of 0.6, 0.3 and 0.3 become 0.5, 0.25 and 0.25.</para>
/// <para>The prediction is the class with the largest result. Equal ones go to the class declared first. The
/// calculation starts from the log odds, which stay finite where a probability rounds to 0. If the log odds of every
/// class are negative infinity, each class gets the same probability.</para>
/// <para>The results are only as good as the separate models. Nothing calibrates them, so a class with a result of 0.5
/// need not occur in half of such rows.</para>
/// </remarks>
/// <typeparam name="TModel">Type of the fitted classifier for one class.</typeparam>
public sealed class OneVersusRestClassificationModel<TModel> : MulticlassClassificationModel
    where TModel : IBinaryClassificationModel
{
    private readonly TModel[] _models;

    // Takes over the array, so the caller must not change it later.
    internal OneVersusRestClassificationModel(int featureCount, ClassLabels classes, TModel[] models)
        : base(featureCount, classes)
    {
        foreach (var model in models)
        {
            if (model.FeatureCount != featureCount)
            {
                throw new InvalidOperationException("The fitted model must have one feature per training column, "
                    + $"{featureCount} and not {model.FeatureCount}.");
            }
        }

        _models = models;
        Models = ImmutableCollectionsMarshal.AsImmutableArray(models);
        AcceptsMissingFeatures = Array.TrueForAll(models, model => model.AcceptsMissingFeatures);
    }

    /// <summary>Gets the separate models, in class order. In each one, the positive label stands for its
    /// class.</summary>
    public IReadOnlyList<TModel> Models { get; }

    /// <summary>Whether every separate model accepts NaN for a missing feature.</summary>
    public override bool AcceptsMissingFeatures { get; }

    /// <summary>Returns the log odds that each separate model gives to its own class.</summary>
    /// <remarks>These are the raw scores, before the probabilities are divided by their total. The result has one row
    /// per observation and one column per class, in the declared order.</remarks>
    /// <param name="features">One row per observation, with the same columns in the same order as in training.</param>
    /// <exception cref="ArgumentException">The features have the wrong shape, or a value is not valid.</exception>
    /// <exception cref="OverflowException">A calculation left the range of a double, so a result is not a
    /// number.</exception>
    public Tensor<double> PredictLogOdds(Tensor<double> features)
    {
        ArgumentNullException.ThrowIfNull(features);
        var view = features.AsReadOnlyTensorSpan();
        var rows = DenseData.CheckWidth(view, FeatureCount);
        DenseData.CheckFeatures(view, acceptsMissingFeatures: AcceptsMissingFeatures);
        var values = new double[checked(rows * Classes.Count)];
        if (rows > 0)
        {
            WriteLogOdds(view, values);
        }

        return Tensor.Create(values, [rows, Classes.Count]);
    }

    /// <inheritdoc/>
    protected override void PredictProbabilitiesCore(in ReadOnlyTensorSpan<double> features, Span<double> destination)
    {
        WriteLogOdds(features, destination);
        while (!destination.IsEmpty)
        {
            OneVersusRest.ToProbabilities(destination[.._models.Length]);
            destination = destination[_models.Length..];
        }
    }

    // Writes one whole row after another. Each model gives the values of a column.
    private void WriteLogOdds(in ReadOnlyTensorSpan<double> features, Span<double> destination)
    {
        var column = new double[destination.Length / _models.Length];
        for (var position = 0; position < _models.Length; position++)
        {
            _models[position].PredictLogOddsInto(features, column);
            for (var row = 0; row < column.Length; row++)
            {
                // The base class of a model checks this. Another implementation might not.
                destination[row * _models.Length + position] = double.IsNaN(column[row])
                    ? throw new OverflowException(
                        "A prediction is not a number, because a calculation left the range of a double.")
                    : column[row];
            }
        }
    }
}
