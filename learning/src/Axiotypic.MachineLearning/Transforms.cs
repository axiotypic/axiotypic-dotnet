// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.MachineLearning;

/// <summary>Configures feature transformations to fit on the training rows.</summary>
public static class Transforms
{
    /// <summary>Centers each column and divides by its training population standard deviation.</summary>
    public static Standardizer Standardize() => new();

    /// <summary>Divides each column of a sparse matrix by its training population standard deviation, without centering
    /// it.</summary>
    public static SparseScaler ScaleSparse() => new();

    /// <summary>Gives each word of the training documents a column, and counts the words of each document.</summary>
    /// <param name="minDocuments">Smallest number of training documents that must contain a word to keep it. The default
    /// keeps every word.</param>
    /// <exception cref="ArgumentOutOfRangeException">The number is not positive.</exception>
    public static WordCounter CountWords(int minDocuments = 1) => new(minDocuments);
}
