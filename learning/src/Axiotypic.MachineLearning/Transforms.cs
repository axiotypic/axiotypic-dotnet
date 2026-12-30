// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.MachineLearning;

/// <summary>Creates plans for learning column scales or a vocabulary from training rows.</summary>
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
    /// and the time and memory of a fit grow with them. Start with 2. A pipeline that counts pairs cannot be saved yet.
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
}
