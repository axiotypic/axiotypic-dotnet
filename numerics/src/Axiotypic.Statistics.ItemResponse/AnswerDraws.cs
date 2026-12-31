// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;

namespace Axiotypic.Statistics.ItemResponse;

/// <summary>Answers that <see cref="AnswerSimulator"/> drew for people who answered the same items.</summary>
/// <param name="set">The people.</param>
/// <param name="rows">The rows of the values of the fit that the answers depend on.</param>
/// <param name="count">The number of draws.</param>
/// <param name="people">The number of people that each draw stands for.</param>
/// <param name="nodeCount">The number of abilities.</param>
/// <param name="hasFunctions">Whether to keep the derivatives for all three functions of ability.</param>
internal sealed class AnswerDraws(AnsweredSet set, int[] rows, int count, double people, int nodeCount, bool hasFunctions)
{
    private const int Functions = ItemCurveSearch.Functions;

    private readonly bool[] _answers = new bool[count * set.Items.Length];
    private readonly double[] _weights = new double[count * nodeCount];
    private readonly double[] _derivatives = new double[count * rows.Length];
    private readonly double[] _functions = new double[hasFunctions ? count * set.Items.Length * Functions : 0];

    internal AnsweredSet Set => set;

    internal int[] Rows => rows;

    internal int Count => count;

    internal double People => people;

    internal bool HasFunctions => hasFunctions;

    internal Span<bool> GetAnswers(int draw) => _answers.AsSpan(draw * set.Items.Length, set.Items.Length);

    /// <summary>
    /// For each draw, the part of any derivative of it that the values of the fit take up by chance. Statistics calls this the
    /// leverage of an observation.
    /// </summary>
    internal double[] Leverages { get; } = new double[count];

    /// <summary>Gets the weights of the abilities given the answers of a draw.</summary>
    internal Span<double> GetWeights(int draw) => _weights.AsSpan(draw * nodeCount, nodeCount);

    /// <summary>Gets the derivative of the logarithm of the chance of a draw for each of <see cref="Rows"/>.</summary>
    internal Span<double> GetDerivatives(int draw) => _derivatives.AsSpan(draw * rows.Length, rows.Length);

    /// <summary>Gets that derivative for each function of ability of each item.</summary>
    internal Span<double> GetFunctions(int draw) =>
        _functions.AsSpan(draw * set.Items.Length * Functions, set.Items.Length * Functions);

    /// <summary>Gets a row of weights for each draw.</summary>
    internal ReadOnlyTensorSpan<double> AllWeights => new(_weights, [count, nodeCount], []);

    /// <summary>Gets a row of derivatives for each draw.</summary>
    internal ReadOnlyTensorSpan<double> AllDerivatives => new(_derivatives, [count, rows.Length], []);

    /// <summary>Gets a row for each draw, with the derivatives for the functions of every item.</summary>
    internal ReadOnlyTensorSpan<double> AllFunctions => new(_functions, [count, set.Items.Length * Functions], []);
}
