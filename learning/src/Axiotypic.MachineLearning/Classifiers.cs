// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.MachineLearning;

/// <summary>Creates plans for predicting which of two labels, or which of several declared classes, a row has.</summary>
/// <remarks>
/// <para>For two labels, call <c>Fit</c> with both labels present. The fitted model can return a probability for the
/// positive label or use its <see cref="LabelRule"/> to make a decision. Use probabilities to measure how confident the
/// model is and labels to count false alarms and misses.</para>
/// <para>For several classes, declare them once with <see cref="ClassLabels"/> and call <c>Fit</c> with every class
/// present. The fitted model returns one probability per class, in the declared order.</para>
/// </remarks>
/// <example>
/// One out of four training rows is positive. The baseline assigns probability 0.25 to every new row, so the default
/// threshold of 0.5 gives label 0.
/// <code>
/// using Axiotypic.MachineLearning;
/// using System.Numerics.Tensors;
///
/// var ages = Tensor.Create(new double[] { 5, 6, 7, 8 }, [4, 1]);
/// var model = Classifiers.PositiveShare().Fit(ages, [0, 0, 1, 0]);
/// var next = Tensor.Create(new double[] { 9 }, [1, 1]);
/// double probability = model.PredictProbabilities(next)[0]; // 0.25
/// double label = model.PredictLabels(next)[0];             // 0
/// </code>
/// </example>
public static class Classifiers
{
    /// <summary>Predicts the share of training rows with the positive label for every row, whatever its features.</summary>
    /// <remarks>
    /// Use it as a baseline. A classifier that learns something from the features should score better. It fits dense and
    /// sparse features.
    /// </remarks>
    /// <param name="labelRule">The two labels, the threshold and what happens at a tie, or null for the labels 1 and 0 and
    /// a threshold of 0.5.</param>
    public static PositiveShareClassifier PositiveShare(LabelRule? labelRule = null) => new(labelRule);

    /// <summary>Predicts each declared class's share of the training rows for every row, whatever its features.</summary>
    /// <remarks>
    /// Use it as a baseline. A classifier that learns something from the features should score better. It predicts the
    /// most common class. If several are equally common, it predicts the one declared first.
    /// </remarks>
    /// <param name="classes">The classes in the order of the probability columns. Each needs a training row with a
    /// weight above 0.</param>
    /// <example>
    /// Two of the four rows are in class A, so its share is 1/2. The other two classes have 1/4 each.
    /// <code>
    /// using Axiotypic.MachineLearning;
    /// using System.Numerics.Tensors;
    ///
    /// var ages = Tensor.Create(new double[] { 5, 6, 7, 8 }, [4, 1]);
    /// var plan = Classifiers.ClassShares(new ClassLabels("A", "B", "C"));
    /// var model = plan.Fit(ages, ["A", "A", "B", "C"]);
    /// var next = Tensor.Create(new double[] { 9 }, [1, 1]);
    /// Tensor&lt;double&gt; probabilities = model.PredictProbabilities(next); // 0.5, 0.25, 0.25
    /// string label = model.PredictLabels(next)[0];                     // "A"
    /// </code>
    /// <code language="fsharp">
    /// open System
    /// open System.Numerics.Tensors
    /// open Axiotypic.MachineLearning
    ///
    /// let column (data: double[]) = Tensor.Create(data, ReadOnlySpan&lt;nativeint&gt;([| nativeint data.Length; 1n |]))
    /// let plan = Classifiers.ClassShares(ClassLabels("A", "B", "C"))
    /// let model = plan.Fit(column [| 5.; 6.; 7.; 8. |], [| "A"; "A"; "B"; "C" |])
    /// let next = column [| 9. |]
    /// let probabilities = model.PredictProbabilities next // 0.5, 0.25, 0.25
    /// let label = (model.PredictLabels next)[0]           // "A"
    /// </code>
    /// </example>
    public static ClassShareClassifier ClassShares(ClassLabels classes) => new(classes);

    /// <summary>Fits logistic regression with a penalty on the squared slopes.</summary>
    /// <remarks>
    /// For each training row, take the negative natural logarithm of the probability assigned to its observed label.
    /// Confident mistakes cost the most. The fit minimizes the sum of these losses plus half the penalty times the sum
    /// of squared slopes. The intercept has no penalty. To put features on a common scale, use
    /// <see cref="Transforms.Standardize"/> for dense features or <see cref="Transforms.ScaleSparse"/> for sparse
    /// features.
    /// </remarks>
    /// <param name="penalty">Positive finite multiplier for half the sum of squared slopes. It keeps the slopes finite
    /// even if a line separates the two labels perfectly.</param>
    /// <param name="labelRule">The two labels, the threshold and what happens at a tie, or null for the labels 1 and 0 and
    /// a threshold of 0.5.</param>
    /// <param name="tolerance">Largest error to accept, between 0 and 1. The fit stops once
    /// <see cref="LogisticClassificationModel.ErrorBound"/> is no larger.</param>
    /// <param name="maxIterations">Largest number of iterations. A fit that needs more throws an exception.</param>
    /// <exception cref="ArgumentOutOfRangeException">The penalty is nonpositive or nonfinite, the tolerance is not
    /// between 0 and 1, or the iteration limit is not positive.</exception>
    public static LogisticClassifier Logistic(double penalty, LabelRule? labelRule = null, double tolerance = 1e-8,
        int maxIterations = 10_000) => new(penalty, labelRule, tolerance, maxIterations);

    /// <summary>Fits logistic regression for several classes, with a penalty on the squared slopes.</summary>
    /// <remarks>
    /// For each training row, take the negative natural logarithm of the probability assigned to its class. The fit
    /// minimizes the sum of these losses plus half the penalty times the sum of squared slopes of every class. The
    /// intercepts have no penalty. To put features on a common scale, use <see cref="Transforms.Standardize"/> to fit the
    /// scales, and give this plan the transformed features.
    /// </remarks>
    /// <param name="classes">The classes in the order of the probability columns. Each needs a training row.</param>
    /// <param name="penalty">Positive finite multiplier for half the sum of squared slopes. It keeps the slopes finite
    /// even if the features separate the classes perfectly.</param>
    /// <param name="tolerance">Largest error to accept, between 0 and 1. The fit stops once
    /// <see cref="MultinomialLogisticClassificationModel.ErrorBound"/> is no larger.</param>
    /// <param name="maxIterations">Largest number of iterations. A fit that needs more throws an exception.</param>
    /// <exception cref="ArgumentOutOfRangeException">The penalty is nonpositive or nonfinite, the tolerance is not
    /// between 0 and 1, or the iteration limit is not positive.</exception>
    /// <example>
    /// Nine children read for 1 to 9 hours a week. The model gives the chance of each level for 2 hours and for 8.
    /// <code>
    /// using Axiotypic.MachineLearning;
    /// using System.Numerics.Tensors;
    ///
    /// var levels = new ClassLabels("below", "expected", "above");
    /// var hours = Tensor.Create(new double[] { 1, 2, 3, 4, 5, 6, 7, 8, 9 }, [9, 1]);
    /// string[] observed =
    ///     ["below", "below", "expected", "below", "expected", "expected", "above", "expected", "above"];
    ///
    /// var model = Classifiers.MultinomialLogistic(levels, penalty: 1).Fit(hours, observed);
    /// var next = Tensor.Create(new double[] { 2, 8 }, [2, 1]);
    /// Tensor&lt;double&gt; probabilities = model.PredictProbabilities(next); // 0.774, 0.222, 0.005 and 0.012, 0.448, 0.540
    /// string[] predicted = model.PredictLabels(next);                    // "below", "above"
    /// </code>
    /// <code language="fsharp">
    /// open System
    /// open System.Numerics.Tensors
    /// open Axiotypic.MachineLearning
    ///
    /// let column (data: float[]) = Tensor.Create(data, ReadOnlySpan&lt;nativeint&gt; [| nativeint data.Length; 1n |])
    /// let levels = ClassLabels("below", "expected", "above")
    /// let hours = column [| 1.; 2.; 3.; 4.; 5.; 6.; 7.; 8.; 9. |]
    /// let observed =
    ///     [| "below"; "below"; "expected"; "below"; "expected"; "expected"; "above"; "expected"; "above" |]
    ///
    /// let model = Classifiers.MultinomialLogistic(levels, penalty = 1.).Fit(hours, observed)
    /// let next = column [| 2.; 8. |]
    /// let probabilities = model.PredictProbabilities next // 0.774, 0.222, 0.005 and 0.012, 0.448, 0.540
    /// let predicted = model.PredictLabels next            // "below", "above"
    /// </code>
    /// </example>
    public static MultinomialLogisticClassifier MultinomialLogistic(ClassLabels classes, double penalty,
        double tolerance = 1e-8, int maxIterations = 10_000) => new(classes, penalty, tolerance, maxIterations);

    /// <summary>Predicts several classes with a classifier for two labels, fitted once for each class.</summary>
    /// <remarks>
    /// <para>The fit for a class gives its rows the positive label and all other rows the negative one. To predict,
    /// each model gives the probability of its own class, and these are divided by their total. The prediction is the
    /// class with the largest result. Equal ones go to the class declared first.</para>
    /// <para>Use it for a classifier that knows only two labels, such as boosted trees. For logistic regression,
    /// <see cref="MultinomialLogistic"/> fits all the classes together. Nothing calibrates the probabilities, so check
    /// them on rows that the fit did not see.</para>
    /// </remarks>
    /// <typeparam name="TModel">Type of the fitted classifier for one class.</typeparam>
    /// <param name="classes">The classes in the order of the probability columns. Each needs a training row with a
    /// weight above 0.</param>
    /// <param name="classifier">The classifier to fit for each class. Any two labels will do. Its probability threshold
    /// must be 0.5, and its rule for a tie has no effect, because the largest probability decides.</param>
    /// <exception cref="ArgumentException">The classifier has a probability threshold other than 0.5.</exception>
    /// <example>
    /// Nine children read for 1 to 9 hours a week. Each of three models separates one level from the other two.
    /// <code>
    /// using Axiotypic.MachineLearning;
    /// using System.Numerics.Tensors;
    ///
    /// var levels = new ClassLabels("below", "expected", "above");
    /// var hours = Tensor.Create(new double[] { 1, 2, 3, 4, 5, 6, 7, 8, 9 }, [9, 1]);
    /// string[] observed =
    ///     ["below", "below", "expected", "below", "expected", "expected", "above", "expected", "above"];
    ///
    /// var model = Classifiers.OneVersusRest(levels, Classifiers.Logistic(penalty: 1)).Fit(hours, observed);
    /// var next = Tensor.Create(new double[] { 2, 9 }, [2, 1]);
    /// Tensor&lt;double&gt; probabilities = model.PredictProbabilities(next); // 0.680, 0.310, 0.010 and 0.006, 0.441, 0.553
    /// string[] predicted = model.PredictLabels(next);                    // "below", "above"
    /// </code>
    /// <code language="fsharp">
    /// open System
    /// open System.Numerics.Tensors
    /// open Axiotypic.MachineLearning
    ///
    /// let column (data: float[]) = Tensor.Create(data, ReadOnlySpan&lt;nativeint&gt; [| nativeint data.Length; 1n |])
    /// let levels = ClassLabels("below", "expected", "above")
    /// let hours = column [| 1.; 2.; 3.; 4.; 5.; 6.; 7.; 8.; 9. |]
    /// let observed =
    ///     [| "below"; "below"; "expected"; "below"; "expected"; "expected"; "above"; "expected"; "above" |]
    ///
    /// let model = Classifiers.OneVersusRest(levels, Classifiers.Logistic(penalty = 1.)).Fit(hours, observed)
    /// let next = column [| 2.; 9. |]
    /// let probabilities = model.PredictProbabilities next // 0.680, 0.310, 0.010 and 0.006, 0.441, 0.553
    /// let predicted = model.PredictLabels next            // "below", "above"
    /// </code>
    /// </example>
    public static OneVersusRestClassifier<TModel> OneVersusRest<TModel>(ClassLabels classes,
        IBinaryClassifier<TModel> classifier) where TModel : IBinaryClassificationModel => new(classes, classifier);
}
