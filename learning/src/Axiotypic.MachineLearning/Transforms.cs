// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.MachineLearning;

/// <summary>Creates plans for learning column scales, principal components, a vocabulary or word weights from training
/// rows.</summary>
/// <remarks>Fit the transform on training rows and apply that same fitted transform to new rows. To keep test data out
/// of this step during validation, put the transform in a <see cref="Pipeline"/>, <see cref="SparsePipeline"/> or
/// <see cref="TextPipeline"/>.</remarks>
public static class Transforms
{
    /// <summary>Subtracts each column's training mean and divides by its training population standard
    /// deviation.</summary>
    /// <remarks>The scale is the square root of the average squared distance from the mean. A constant column gets
    /// scale 1. For example, training values 2 and 6 have mean 4 and scale 2, so they become −1 and 1. A new value of 8
    /// becomes 2.</remarks>
    public static Standardizer Standardize() => new();

    /// <summary>Replaces the columns with a smaller number that keeps as much of the variance as possible.</summary>
    /// <remarks>The new columns are the principal components of the training rows. The variance divides by the number of
    /// rows. If the columns have different units, fit <see cref="Standardize"/> first and pass its result to this
    /// plan. To find clusters of the projected rows, use a <see cref="ProjectionPipeline"/>. A
    /// <see cref="Pipeline"/> does not accept this plan. To validate it before a regressor, fit both inside a
    /// <see cref="Regressor{TModel}"/> of your own, so that each fold learns its own axes.</remarks>
    /// <param name="count">Number of components to keep. The training data need at least this many columns and one more
    /// row, and must vary in this many independent directions.</param>
    /// <exception cref="ArgumentOutOfRangeException">The number is not positive.</exception>
    /// <example>
    /// These rows lie on a line, so one component keeps everything. The axis is (0.71, 0.71), and each new value is the
    /// distance along the line from the mean (1, 1).
    /// <code>
    /// using Axiotypic.MachineLearning;
    /// using System.Numerics.Tensors;
    ///
    /// var rows = Tensor.Create(new double[] { 0, 0, 1, 1, 2, 2 }, [3, 2]);
    /// var fitted = Transforms.PrincipalComponents(count: 1).Fit(rows);
    /// double variance = fitted.ExplainedVariances[0]; // About 1.333
    /// var next = Tensor.Create(new double[] { 3, 3 }, [1, 2]);
    /// double distance = fitted.Transform(next)[0, 0]; // About 2.828
    /// </code>
    /// </example>
    public static PrincipalComponents PrincipalComponents(int count) => new(count);

    /// <summary>Divides each column of a sparse matrix by its training population standard deviation, without centering
    /// it.</summary>
    /// <remarks>Unstored entries count as zeros when learning the scale. Dividing without subtracting a mean keeps
    /// those zeros at zero. Constant columns have scale 1.</remarks>
    public static SparseScaler ScaleSparse() => new();

    /// <summary>Gives each word of the training documents a column, and counts the words of each document.</summary>
    /// <param name="minDocuments">Smallest number of training documents that must contain a word to keep it. The default
    /// keeps every word.</param>
    /// <exception cref="ArgumentOutOfRangeException">The number is not positive.</exception>
    /// <example>
    /// A repeated word in one document counts only once toward the minimum. Each occurrence still counts when
    /// transforming new documents.
    /// <code>
    /// using Axiotypic.MachineLearning;
    ///
    /// var counter = Transforms.CountWords(minDocuments: 2).Fit(["red red pear", "green pear"]);
    /// var counts = counter.Transform(["red pear pear", "apple"]);
    /// double pears = counts[0, 0]; // 2. Only "pear" is in the vocabulary.
    /// double unknown = counts[1, 0]; // 0
    /// </code>
    /// </example>
    public static WordCounter CountWords(int minDocuments = 1) => new(minDocuments, includesPairs: false);

    /// <summary>Gives each word, and each pair of adjacent words, of the training documents a column. It counts both in each
    /// document.</summary>
    /// <remarks>
    /// Counts of words alone lose the order of the words. Pairs keep some of it, so <c>cheap not quiet</c> and
    /// <c>quiet not cheap</c> get different rows. Whether that improves predictions depends on the documents, so compare both
    /// plans on the same folds. Most pairs are rare. With a minimum of 1, the columns can outnumber the words many times over,
    /// and the time and memory of a fit grow with them. Start with 2.
    /// </remarks>
    /// <param name="minDocuments">Smallest number of training documents that must contain a word or a pair to keep it.</param>
    /// <exception cref="ArgumentOutOfRangeException">The number is not positive.</exception>
    /// <example>
    /// <code>
    /// using Axiotypic.MachineLearning;
    ///
    /// var counter = Transforms.CountWordsAndPairs(minDocuments: 1).Fit(["red blue red"]);
    /// var names = string.Join(", ", counter.Words); // blue, blue red, red, red blue
    /// var counts = counter.Transform(["Red, blue!", "red green blue"]);
    /// double together = counts[0, 3]; // 1
    /// double apart = counts[1, 3]; // 0, because "green" stands between the words.
    /// </code>
    /// </example>
    public static WordCounter CountWordsAndPairs(int minDocuments) => new(minDocuments, includesPairs: true);

    /// <summary>Weights each word by how rare it is in the training documents, and scales each document to length 1. This is
    /// a form of TF-IDF.</summary>
    /// <remarks>
    /// A model of plain counts treats a long document as strong evidence, because its counts are large. It also treats a word
    /// that most documents contain like any other word. <see cref="WordWeighter"/> gives the formula that changes both.
    /// Whether that improves predictions depends on the documents. It can make them worse, for example if the length of a
    /// document or its most common words matter. Compare both plans on the same folds, and search for the penalty of each
    /// one separately.
    /// </remarks>
    /// <example>
    /// Two of these three documents contain <c>red</c>, two contain <c>blue</c> and one contains <c>green</c>.
    /// <code>
    /// using Axiotypic.MachineLearning;
    ///
    /// string[] documents = ["red red", "red blue", "blue green"];
    /// var counter = Transforms.CountWords().Fit(documents);
    /// var weighter = Transforms.WeightWords().Fit(counter.Transform(documents));
    /// double blue = weighter.Weights[0]; // About 1.288
    /// double green = weighter.Weights[1]; // About 1.693
    /// var weighted = weighter.Transform(counter.Transform(["red red blue"]));
    /// double newBlue = weighted[0, 0]; // About 0.509
    /// double newRed = weighted[0, 2]; // About 0.861
    /// </code>
    /// </example>
    public static WordWeighter WeightWords() => new();
}
