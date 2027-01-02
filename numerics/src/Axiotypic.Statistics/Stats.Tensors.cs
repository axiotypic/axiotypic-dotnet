// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;
using System.Runtime.CompilerServices;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics;

public static partial class Stats
{
    // Prefer the span overloads for calls with arrays, collection expressions or default literals.
    /// <inheritdoc cref="MeanAsDouble{T}(ReadOnlySpan{T})"/>
    /// <exception cref="NumericsArgumentException">The tensor must have rank one.</exception>
    [OverloadResolutionPriority(-1)]
    public static double MeanAsDouble<T>(this ReadOnlyTensorSpan<T> span)
        where T : struct, INumberBase<T>
    {
        using var sample = new TensorSample<T>(span);
        return MeanAsDouble(sample.Values);
    }

    /// <inheritdoc cref="Mean{T}(ReadOnlySpan{T})"/>
    /// <exception cref="NumericsArgumentException">The tensor must have rank one.</exception>
    [OverloadResolutionPriority(-1)]
    public static T Mean<T>(this ReadOnlyTensorSpan<T> span)
        where T : struct, INumberBase<T>
    {
        return Mean<T, T>(span);
    }

    /// <inheritdoc cref="Mean{T, TResult}(ReadOnlySpan{T})"/>
    /// <exception cref="NumericsArgumentException">The tensor must have rank one.</exception>
    [OverloadResolutionPriority(-1)]
    public static TResult Mean<T, TResult>(this ReadOnlyTensorSpan<T> span)
        where T : struct, INumberBase<T>
        where TResult : struct, INumberBase<TResult>
    {
        using var sample = new TensorSample<T>(span);
        return Mean<T, TResult>(sample.Values);
    }

    /// <inheritdoc cref="GeometricMean{T}(ReadOnlySpan{T})"/>
    /// <exception cref="NumericsArgumentException">The tensor must have rank one.</exception>
    [OverloadResolutionPriority(-1)]
    public static T GeometricMean<T>(this ReadOnlyTensorSpan<T> sequence)
        where T : struct, ILogarithmicFunctions<T>, IExponentialFunctions<T>
    {
        return GeometricMean<T, T>(sequence);
    }

    /// <inheritdoc cref="GeometricMean{T, TResult}(ReadOnlySpan{T})"/>
    /// <exception cref="NumericsArgumentException">The tensor must have rank one.</exception>
    [OverloadResolutionPriority(-1)]
    public static TResult GeometricMean<T, TResult>(this ReadOnlyTensorSpan<T> sequence)
        where T : struct, INumberBase<T>
        where TResult : struct, ILogarithmicFunctions<TResult>, IExponentialFunctions<TResult>
    {
        using var sample = new TensorSample<T>(sequence);
        return GeometricMean<T, TResult>(sample.Values);
    }

    /// <inheritdoc cref="HarmonicMean{T}(ReadOnlySpan{T})"/>
    /// <exception cref="NumericsArgumentException">The tensor must have rank one.</exception>
    [OverloadResolutionPriority(-1)]
    public static T HarmonicMean<T>(this ReadOnlyTensorSpan<T> sequence)
        where T : struct, IFloatingPoint<T>
    {
        return HarmonicMean<T, T>(sequence);
    }

    /// <inheritdoc cref="HarmonicMean{T, TResult}(ReadOnlySpan{T})"/>
    /// <exception cref="NumericsArgumentException">The tensor must have rank one.</exception>
    [OverloadResolutionPriority(-1)]
    public static TResult HarmonicMean<T, TResult>(this ReadOnlyTensorSpan<T> sequence)
        where T : struct, INumberBase<T>
        where TResult : struct, IFloatingPoint<TResult>
    {
        using var sample = new TensorSample<T>(sequence);
        return HarmonicMean<T, TResult>(sample.Values);
    }

    /// <inheritdoc cref="Median{T}(ReadOnlySpan{T}, MedianMethod)"/>
    /// <exception cref="NumericsArgumentException">The tensor must have rank one.</exception>
    [OverloadResolutionPriority(-1)]
    public static T Median<T>(this ReadOnlyTensorSpan<T> span, MedianMethod median = MedianMethod.MeanOfMiddleTwo)
        where T : struct, INumber<T>
    {
        return Median<T, T>(span, median);
    }

    /// <inheritdoc cref="Median{T, TResult}(ReadOnlySpan{T}, MedianMethod)"/>
    /// <exception cref="NumericsArgumentException">The tensor must have rank one.</exception>
    [OverloadResolutionPriority(-1)]
    public static TResult Median<T, TResult>(
        this ReadOnlyTensorSpan<T> span,
        MedianMethod median = MedianMethod.MeanOfMiddleTwo)
        where T : struct, INumber<T>
        where TResult : struct, INumberBase<TResult>
    {
        using var sample = new TensorSample<T>(span);
        return Median<T, TResult>(sample.Values, median);
    }

    /// <inheritdoc cref="Mode{T}(ReadOnlySpan{T})"/>
    /// <exception cref="NumericsArgumentException">The tensor must have rank one.</exception>
    [OverloadResolutionPriority(-1)]
    public static T Mode<T>(this ReadOnlyTensorSpan<T> span)
        where T : struct, INumberBase<T>
    {
        return Mode<T, T>(span);
    }

    /// <inheritdoc cref="Mode{T, TResult}(ReadOnlySpan{T})"/>
    /// <exception cref="NumericsArgumentException">The tensor must have rank one.</exception>
    [OverloadResolutionPriority(-1)]
    public static TResult Mode<T, TResult>(this ReadOnlyTensorSpan<T> span)
        where T : struct, INumberBase<T>
        where TResult : struct, INumberBase<TResult>
    {
        using var sample = new TensorSample<T>(span);
        return Mode<T, TResult>(sample.Values);
    }

    /// <inheritdoc cref="VarianceAsDouble{T}(ReadOnlySpan{T}, double?)"/>
    /// <exception cref="NumericsArgumentException">The tensor must have rank one.</exception>
    [OverloadResolutionPriority(-1)]
    public static double VarianceAsDouble<T>(this ReadOnlyTensorSpan<T> span, double? mean = null)
        where T : struct, INumberBase<T>
    {
        using var sample = new TensorSample<T>(span);
        return VarianceAsDouble(sample.Values, mean);
    }

    /// <inheritdoc cref="PopulationVarianceAsDouble{T}(ReadOnlySpan{T}, double?)"/>
    /// <exception cref="NumericsArgumentException">The tensor must have rank one.</exception>
    [OverloadResolutionPriority(-1)]
    public static double PopulationVarianceAsDouble<T>(this ReadOnlyTensorSpan<T> span, double? mean = null)
        where T : struct, INumberBase<T>
    {
        using var sample = new TensorSample<T>(span);
        return PopulationVarianceAsDouble(sample.Values, mean);
    }

    /// <inheritdoc cref="Variance{T}(ReadOnlySpan{T}, T?)"/>
    /// <exception cref="NumericsArgumentException">The tensor must have rank one.</exception>
    [OverloadResolutionPriority(-1)]
    public static T Variance<T>(this ReadOnlyTensorSpan<T> span, T? mean = default)
        where T : struct, INumberBase<T>
    {
        return Variance<T, T>(span, mean);
    }

    /// <inheritdoc cref="Variance{T, TResult}(ReadOnlySpan{T}, T?)"/>
    /// <exception cref="NumericsArgumentException">The tensor must have rank one.</exception>
    [OverloadResolutionPriority(-1)]
    public static TResult Variance<T, TResult>(this ReadOnlyTensorSpan<T> span, T? mean = default)
        where T : struct, INumberBase<T>
        where TResult : struct, INumberBase<TResult>
    {
        using var sample = new TensorSample<T>(span);
        return Variance<T, TResult>(sample.Values, mean);
    }

    /// <inheritdoc cref="PopulationVariance{T}(ReadOnlySpan{T}, T?)"/>
    /// <exception cref="NumericsArgumentException">The tensor must have rank one.</exception>
    [OverloadResolutionPriority(-1)]
    public static T PopulationVariance<T>(this ReadOnlyTensorSpan<T> span, T? mean = default)
        where T : struct, INumberBase<T>
    {
        return PopulationVariance<T, T>(span, mean);
    }

    /// <inheritdoc cref="PopulationVariance{T, TResult}(ReadOnlySpan{T}, T?)"/>
    /// <exception cref="NumericsArgumentException">The tensor must have rank one.</exception>
    [OverloadResolutionPriority(-1)]
    public static TResult PopulationVariance<T, TResult>(this ReadOnlyTensorSpan<T> span, T? mean = default)
        where T : struct, INumberBase<T>
        where TResult : struct, INumberBase<TResult>
    {
        using var sample = new TensorSample<T>(span);
        return PopulationVariance<T, TResult>(sample.Values, mean);
    }

    /// <inheritdoc cref="ComplexVariance(ReadOnlySpan{Complex}, Complex?)"/>
    /// <exception cref="NumericsArgumentException">The tensor must have rank one.</exception>
    [OverloadResolutionPriority(-1)]
    public static double ComplexVariance(this ReadOnlyTensorSpan<Complex> span, Complex? mean = null)
    {
        using var sample = new TensorSample<Complex>(span);
        return ComplexVariance(sample.Values, mean);
    }

    /// <inheritdoc cref="PopulationComplexVariance(ReadOnlySpan{Complex}, Complex?)"/>
    /// <exception cref="NumericsArgumentException">The tensor must have rank one.</exception>
    [OverloadResolutionPriority(-1)]
    public static double PopulationComplexVariance(this ReadOnlyTensorSpan<Complex> span, Complex? mean = null)
    {
        using var sample = new TensorSample<Complex>(span);
        return PopulationComplexVariance(sample.Values, mean);
    }

    /// <inheritdoc cref="PseudoVariance(ReadOnlySpan{Complex}, Complex?)"/>
    /// <exception cref="NumericsArgumentException">The tensor must have rank one.</exception>
    [OverloadResolutionPriority(-1)]
    public static Complex PseudoVariance(this ReadOnlyTensorSpan<Complex> span, Complex? mean = null)
    {
        using var sample = new TensorSample<Complex>(span);
        return PseudoVariance(sample.Values, mean);
    }

    /// <inheritdoc cref="PopulationPseudoVariance(ReadOnlySpan{Complex}, Complex?)"/>
    /// <exception cref="NumericsArgumentException">The tensor must have rank one.</exception>
    [OverloadResolutionPriority(-1)]
    public static Complex PopulationPseudoVariance(this ReadOnlyTensorSpan<Complex> span, Complex? mean = null)
    {
        using var sample = new TensorSample<Complex>(span);
        return PopulationPseudoVariance(sample.Values, mean);
    }

    /// <inheritdoc cref="StandardDeviation{T}(ReadOnlySpan{T})"/>
    /// <exception cref="NumericsArgumentException">The tensor must have rank one.</exception>
    [OverloadResolutionPriority(-1)]
    public static T StandardDeviation<T>(this ReadOnlyTensorSpan<T> span)
        where T : struct, IRootFunctions<T>
    {
        return StandardDeviation<T, T>(span);
    }

    /// <inheritdoc cref="StandardDeviation{T, TResult}(ReadOnlySpan{T})"/>
    /// <exception cref="NumericsArgumentException">The tensor must have rank one.</exception>
    [OverloadResolutionPriority(-1)]
    public static TResult StandardDeviation<T, TResult>(this ReadOnlyTensorSpan<T> span)
        where T : struct, INumberBase<T>
        where TResult : struct, IRootFunctions<TResult>
    {
        using var sample = new TensorSample<T>(span);
        return StandardDeviation<T, TResult>(sample.Values);
    }

    /// <inheritdoc cref="PopulationStandardDeviation{T}(ReadOnlySpan{T})"/>
    /// <exception cref="NumericsArgumentException">The tensor must have rank one.</exception>
    [OverloadResolutionPriority(-1)]
    public static T PopulationStandardDeviation<T>(this ReadOnlyTensorSpan<T> span)
        where T : struct, IRootFunctions<T>
    {
        return PopulationStandardDeviation<T, T>(span);
    }

    /// <inheritdoc cref="PopulationStandardDeviation{T, TResult}(ReadOnlySpan{T})"/>
    /// <exception cref="NumericsArgumentException">The tensor must have rank one.</exception>
    [OverloadResolutionPriority(-1)]
    public static TResult PopulationStandardDeviation<T, TResult>(this ReadOnlyTensorSpan<T> span)
        where T : struct, INumberBase<T>
        where TResult : struct, IRootFunctions<TResult>
    {
        using var sample = new TensorSample<T>(span);
        return PopulationStandardDeviation<T, TResult>(sample.Values);
    }

    /// <inheritdoc cref="Skewness{T}(ReadOnlySpan{T})"/>
    /// <exception cref="NumericsArgumentException">The tensor must have rank one.</exception>
    [OverloadResolutionPriority(-1)]
    public static T Skewness<T>(this ReadOnlyTensorSpan<T> span)
        where T : struct, IFloatingPointIeee754<T>
    {
        return Skewness<T, T>(span);
    }

    /// <inheritdoc cref="Skewness{T, TResult}(ReadOnlySpan{T})"/>
    /// <exception cref="NumericsArgumentException">The tensor must have rank one.</exception>
    [OverloadResolutionPriority(-1)]
    public static TResult Skewness<T, TResult>(this ReadOnlyTensorSpan<T> span)
        where T : struct, INumberBase<T>
        where TResult : struct, IFloatingPointIeee754<TResult>
    {
        using var sample = new TensorSample<T>(span);
        return Skewness<T, TResult>(sample.Values);
    }

    /// <inheritdoc cref="PopulationSkewness{T}(ReadOnlySpan{T})"/>
    /// <exception cref="NumericsArgumentException">The tensor must have rank one.</exception>
    [OverloadResolutionPriority(-1)]
    public static T PopulationSkewness<T>(this ReadOnlyTensorSpan<T> span)
        where T : struct, IFloatingPointIeee754<T>
    {
        return PopulationSkewness<T, T>(span);
    }

    /// <inheritdoc cref="PopulationSkewness{T, TResult}(ReadOnlySpan{T})"/>
    /// <exception cref="NumericsArgumentException">The tensor must have rank one.</exception>
    [OverloadResolutionPriority(-1)]
    public static TResult PopulationSkewness<T, TResult>(this ReadOnlyTensorSpan<T> span)
        where T : struct, INumberBase<T>
        where TResult : struct, IFloatingPointIeee754<TResult>
    {
        using var sample = new TensorSample<T>(span);
        return PopulationSkewness<T, TResult>(sample.Values);
    }

    /// <inheritdoc cref="Kurtosis{T}(ReadOnlySpan{T})"/>
    /// <exception cref="NumericsArgumentException">The tensor must have rank one.</exception>
    [OverloadResolutionPriority(-1)]
    public static T Kurtosis<T>(this ReadOnlyTensorSpan<T> span)
        where T : struct, IFloatingPointIeee754<T>
    {
        return Kurtosis<T, T>(span);
    }

    /// <inheritdoc cref="Kurtosis{T, TResult}(ReadOnlySpan{T})"/>
    /// <exception cref="NumericsArgumentException">The tensor must have rank one.</exception>
    [OverloadResolutionPriority(-1)]
    public static TResult Kurtosis<T, TResult>(this ReadOnlyTensorSpan<T> span)
        where T : struct, INumberBase<T>
        where TResult : struct, IFloatingPointIeee754<TResult>
    {
        using var sample = new TensorSample<T>(span);
        return Kurtosis<T, TResult>(sample.Values);
    }

    /// <inheritdoc cref="PopulationKurtosis{T}(ReadOnlySpan{T})"/>
    /// <exception cref="NumericsArgumentException">The tensor must have rank one.</exception>
    [OverloadResolutionPriority(-1)]
    public static T PopulationKurtosis<T>(this ReadOnlyTensorSpan<T> span)
        where T : struct, IFloatingPointIeee754<T>
    {
        return PopulationKurtosis<T, T>(span);
    }

    /// <inheritdoc cref="PopulationKurtosis{T, TResult}(ReadOnlySpan{T})"/>
    /// <exception cref="NumericsArgumentException">The tensor must have rank one.</exception>
    [OverloadResolutionPriority(-1)]
    public static TResult PopulationKurtosis<T, TResult>(this ReadOnlyTensorSpan<T> span)
        where T : struct, INumberBase<T>
        where TResult : struct, IFloatingPointIeee754<TResult>
    {
        using var sample = new TensorSample<T>(span);
        return PopulationKurtosis<T, TResult>(sample.Values);
    }

    /// <inheritdoc cref="Describe{T}(ReadOnlySpan{T}, QuantileMethod)"/>
    /// <exception cref="NumericsArgumentException">The tensor must have rank one.</exception>
    [OverloadResolutionPriority(-1)]
    public static DescriptiveStatistics<T> Describe<T>(
        this ReadOnlyTensorSpan<T> span,
        QuantileMethod method = QuantileMethod.Linear)
        where T : struct, IFloatingPointIeee754<T>
    {
        return Describe<T, T>(span, method);
    }

    /// <inheritdoc cref="Describe{T, TResult}(ReadOnlySpan{T}, QuantileMethod)"/>
    /// <exception cref="NumericsArgumentException">The tensor must have rank one.</exception>
    [OverloadResolutionPriority(-1)]
    public static DescriptiveStatistics<TResult> Describe<T, TResult>(
        this ReadOnlyTensorSpan<T> span,
        QuantileMethod method = QuantileMethod.Linear)
        where T : struct, INumberBase<T>
        where TResult : struct, IFloatingPointIeee754<TResult>
    {
        using var sample = new TensorSample<T>(span);
        return Describe<T, TResult>(sample.Values, method);
    }

    /// <inheritdoc cref="SumChecked{T}(ReadOnlySpan{T})"/>
    /// <exception cref="NumericsArgumentException">The tensor must have rank one.</exception>
    [OverloadResolutionPriority(-1)]
    public static T SumChecked<T>(this ReadOnlyTensorSpan<T> span)
        where T : struct, INumberBase<T>
    {
        return SumChecked<T, T>(span);
    }

    /// <inheritdoc cref="SumChecked{T, TResult}(ReadOnlySpan{T})"/>
    /// <exception cref="NumericsArgumentException">The tensor must have rank one.</exception>
    [OverloadResolutionPriority(-1)]
    public static TResult SumChecked<T, TResult>(this ReadOnlyTensorSpan<T> span)
        where T : struct, INumberBase<T>
        where TResult : struct, INumberBase<TResult>
    {
        using var sample = new TensorSample<T>(span);
        return SumChecked<T, TResult>(sample.Values);
    }

    /// <inheritdoc cref="SumChecked{T}(ReadOnlySpan{T}, SummationCompensation)"/>
    /// <exception cref="NumericsArgumentException">The tensor must have rank one.</exception>
    [OverloadResolutionPriority(-1)]
    public static T SumChecked<T>(
        this ReadOnlyTensorSpan<T> span,
        SummationCompensation summation = SummationCompensation.None)
        where T : struct, IFloatingPointIeee754<T>
    {
        return SumChecked<T, T>(span, summation);
    }

    /// <inheritdoc cref="SumChecked{T, TResult}(ReadOnlySpan{T}, SummationCompensation)"/>
    /// <exception cref="NumericsArgumentException">The tensor must have rank one.</exception>
    [OverloadResolutionPriority(-1)]
    public static TResult SumChecked<T, TResult>(
        this ReadOnlyTensorSpan<T> span,
        SummationCompensation summation = SummationCompensation.None)
        where T : struct, IFloatingPointIeee754<T>
        where TResult : struct, IFloatingPointIeee754<TResult>
    {
        using var sample = new TensorSample<T>(span);
        return SumChecked<T, TResult>(sample.Values, summation);
    }

    /// <inheritdoc cref="Quantile{T}(ReadOnlySpan{T}, double, QuantileMethod)"/>
    /// <exception cref="NumericsArgumentException">The tensor must have rank one.</exception>
    [OverloadResolutionPriority(-1)]
    public static T Quantile<T>(
        this ReadOnlyTensorSpan<T> span,
        double probability,
        QuantileMethod method = QuantileMethod.Linear)
        where T : struct, IFloatingPointIeee754<T>
    {
        return Quantile<T, T>(span, probability, method);
    }

    /// <inheritdoc cref="Quantile{T, TResult}(ReadOnlySpan{T}, double, QuantileMethod)"/>
    /// <exception cref="NumericsArgumentException">The tensor must have rank one.</exception>
    [OverloadResolutionPriority(-1)]
    public static TResult Quantile<T, TResult>(
        this ReadOnlyTensorSpan<T> span,
        double probability,
        QuantileMethod method = QuantileMethod.Linear)
        where T : struct, INumberBase<T>
        where TResult : struct, IFloatingPointIeee754<TResult>
    {
        using var sample = new TensorSample<T>(span);
        return Quantile<T, TResult>(sample.Values, probability, method);
    }

    /// <inheritdoc cref="PearsonCorrelation{T}(ReadOnlySpan{T}, ReadOnlySpan{T})"/>
    /// <exception cref="NumericsArgumentException">Both tensors must have rank one.</exception>
    [OverloadResolutionPriority(-1)]
    public static T PearsonCorrelation<T>(this ReadOnlyTensorSpan<T> x, ReadOnlyTensorSpan<T> y)
        where T : struct, IFloatingPointIeee754<T>
    {
        return PearsonCorrelation<T, T, T>(x, y);
    }

    /// <inheritdoc cref="PearsonCorrelation{TX, TY, TResult}(ReadOnlySpan{TX}, ReadOnlySpan{TY})"/>
    /// <exception cref="NumericsArgumentException">Both tensors must have rank one.</exception>
    [OverloadResolutionPriority(-1)]
    public static TResult PearsonCorrelation<TX, TY, TResult>(this ReadOnlyTensorSpan<TX> x, ReadOnlyTensorSpan<TY> y)
        where TX : struct, INumberBase<TX>
        where TY : struct, INumberBase<TY>
        where TResult : struct, IFloatingPointIeee754<TResult>
    {
        ValidatePairs(TensorViews.VectorLength(x), TensorViews.VectorLength(y));
        using var first = new TensorSample<TX>(x);
        using var second = new TensorSample<TY>(y);
        return PearsonCorrelation<TX, TY, TResult>(first.Values, second.Values);
    }

    /// <inheritdoc cref="SpearmanCorrelation{T}(ReadOnlySpan{T}, ReadOnlySpan{T})"/>
    /// <exception cref="NumericsArgumentException">Both tensors must have rank one.</exception>
    [OverloadResolutionPriority(-1)]
    public static T SpearmanCorrelation<T>(this ReadOnlyTensorSpan<T> x, ReadOnlyTensorSpan<T> y)
        where T : struct, IFloatingPointIeee754<T>
    {
        return SpearmanCorrelation<T, T, T>(x, y);
    }

    /// <inheritdoc cref="SpearmanCorrelation{TX, TY, TResult}(ReadOnlySpan{TX}, ReadOnlySpan{TY})"/>
    /// <exception cref="NumericsArgumentException">Both tensors must have rank one.</exception>
    [OverloadResolutionPriority(-1)]
    public static TResult SpearmanCorrelation<TX, TY, TResult>(this ReadOnlyTensorSpan<TX> x, ReadOnlyTensorSpan<TY> y)
        where TX : struct, INumber<TX>
        where TY : struct, INumber<TY>
        where TResult : struct, IFloatingPointIeee754<TResult>
    {
        ValidatePairs(TensorViews.VectorLength(x), TensorViews.VectorLength(y));
        using var first = new TensorSample<TX>(x);
        using var second = new TensorSample<TY>(y);
        return SpearmanCorrelation<TX, TY, TResult>(first.Values, second.Values);
    }

    /// <inheritdoc cref="KendallCorrelation{T}(ReadOnlySpan{T}, ReadOnlySpan{T})"/>
    /// <exception cref="NumericsArgumentException">Both tensors must have rank one.</exception>
    [OverloadResolutionPriority(-1)]
    public static T KendallCorrelation<T>(this ReadOnlyTensorSpan<T> x, ReadOnlyTensorSpan<T> y)
        where T : struct, IFloatingPointIeee754<T>
    {
        return KendallCorrelation<T, T, T>(x, y);
    }

    /// <inheritdoc cref="KendallCorrelation{TX, TY, TResult}(ReadOnlySpan{TX}, ReadOnlySpan{TY})"/>
    /// <exception cref="NumericsArgumentException">Both tensors must have rank one.</exception>
    [OverloadResolutionPriority(-1)]
    public static TResult KendallCorrelation<TX, TY, TResult>(this ReadOnlyTensorSpan<TX> x, ReadOnlyTensorSpan<TY> y)
        where TX : struct, INumber<TX>
        where TY : struct, INumber<TY>
        where TResult : struct, IFloatingPointIeee754<TResult>
    {
        ValidatePairs(TensorViews.VectorLength(x), TensorViews.VectorLength(y));
        using var first = new TensorSample<TX>(x);
        using var second = new TensorSample<TY>(y);
        return KendallCorrelation<TX, TY, TResult>(first.Values, second.Values);
    }

    /// <inheritdoc cref="DistanceCorrelation{T}(ReadOnlySpan{T}, ReadOnlySpan{T})"/>
    /// <exception cref="NumericsArgumentException">Both tensors must have rank one.</exception>
    [OverloadResolutionPriority(-1)]
    public static T DistanceCorrelation<T>(this ReadOnlyTensorSpan<T> x, ReadOnlyTensorSpan<T> y)
        where T : struct, IFloatingPointIeee754<T>
    {
        return DistanceCorrelation<T, T, T>(x, y);
    }

    /// <inheritdoc cref="DistanceCorrelation{TX, TY, TResult}(ReadOnlySpan{TX}, ReadOnlySpan{TY})"/>
    /// <exception cref="NumericsArgumentException">Both tensors must have rank one.</exception>
    [OverloadResolutionPriority(-1)]
    public static TResult DistanceCorrelation<TX, TY, TResult>(this ReadOnlyTensorSpan<TX> x, ReadOnlyTensorSpan<TY> y)
        where TX : struct, INumber<TX>
        where TY : struct, INumber<TY>
        where TResult : struct, IFloatingPointIeee754<TResult>
    {
        ValidatePairs(TensorViews.VectorLength(x), TensorViews.VectorLength(y));
        using var first = new TensorSample<TX>(x);
        using var second = new TensorSample<TY>(y);
        return DistanceCorrelation<TX, TY, TResult>(first.Values, second.Values);
    }

    /// <inheritdoc cref="BiasCorrectedSquaredDistanceCorrelation{T}(ReadOnlySpan{T}, ReadOnlySpan{T})"/>
    /// <exception cref="NumericsArgumentException">Both tensors must have rank one.</exception>
    [OverloadResolutionPriority(-1)]
    public static T BiasCorrectedSquaredDistanceCorrelation<T>(this ReadOnlyTensorSpan<T> x, ReadOnlyTensorSpan<T> y)
        where T : struct, IFloatingPointIeee754<T>
    {
        return BiasCorrectedSquaredDistanceCorrelation<T, T, T>(x, y);
    }

    /// <inheritdoc cref="BiasCorrectedSquaredDistanceCorrelation{TX, TY, TResult}(ReadOnlySpan{TX}, ReadOnlySpan{TY})"/>
    /// <exception cref="NumericsArgumentException">Both tensors must have rank one.</exception>
    [OverloadResolutionPriority(-1)]
    public static TResult BiasCorrectedSquaredDistanceCorrelation<TX, TY, TResult>(
        this ReadOnlyTensorSpan<TX> x, ReadOnlyTensorSpan<TY> y)
        where TX : struct, INumber<TX>
        where TY : struct, INumber<TY>
        where TResult : struct, IFloatingPointIeee754<TResult>
    {
        ValidatePairs(TensorViews.VectorLength(x), TensorViews.VectorLength(y));
        using var first = new TensorSample<TX>(x);
        using var second = new TensorSample<TY>(y);
        return BiasCorrectedSquaredDistanceCorrelation<TX, TY, TResult>(first.Values, second.Values);
    }

    /// <inheritdoc cref="ConcordanceCorrelation{T}(ReadOnlySpan{T}, ReadOnlySpan{T})"/>
    /// <exception cref="NumericsArgumentException">Both tensors must have rank one.</exception>
    [OverloadResolutionPriority(-1)]
    public static T ConcordanceCorrelation<T>(this ReadOnlyTensorSpan<T> x, ReadOnlyTensorSpan<T> y)
        where T : struct, IFloatingPointIeee754<T>
    {
        return ConcordanceCorrelation<T, T, T>(x, y);
    }

    /// <inheritdoc cref="ConcordanceCorrelation{TX, TY, TResult}(ReadOnlySpan{TX}, ReadOnlySpan{TY})"/>
    /// <exception cref="NumericsArgumentException">Both tensors must have rank one.</exception>
    [OverloadResolutionPriority(-1)]
    public static TResult ConcordanceCorrelation<TX, TY, TResult>(
        this ReadOnlyTensorSpan<TX> x,
        ReadOnlyTensorSpan<TY> y)
        where TX : struct, INumberBase<TX>
        where TY : struct, INumberBase<TY>
        where TResult : struct, IFloatingPointIeee754<TResult>
    {
        ValidatePairs(TensorViews.VectorLength(x), TensorViews.VectorLength(y));
        using var first = new TensorSample<TX>(x);
        using var second = new TensorSample<TY>(y);
        return ConcordanceCorrelation<TX, TY, TResult>(first.Values, second.Values);
    }

    /// <inheritdoc cref="CorrelationRatio{TGroup, T}(ReadOnlySpan{TGroup}, ReadOnlySpan{T})"/>
    /// <exception cref="NumericsArgumentException">Both tensors must have rank one.</exception>
    [OverloadResolutionPriority(-1)]
    public static T CorrelationRatio<TGroup, T>(this ReadOnlyTensorSpan<TGroup> groups, ReadOnlyTensorSpan<T> values)
        where TGroup : IEquatable<TGroup>
        where T : struct, IFloatingPointIeee754<T>
    {
        return CorrelationRatio<TGroup, T, T>(groups, values);
    }

    /// <inheritdoc cref="CorrelationRatio{TGroup, T, TResult}(ReadOnlySpan{TGroup}, ReadOnlySpan{T})"/>
    /// <exception cref="NumericsArgumentException">Both tensors must have rank one.</exception>
    [OverloadResolutionPriority(-1)]
    public static TResult CorrelationRatio<TGroup, T, TResult>(
        this ReadOnlyTensorSpan<TGroup> groups, ReadOnlyTensorSpan<T> values)
        where TGroup : IEquatable<TGroup>
        where T : struct, INumberBase<T>
        where TResult : struct, IFloatingPointIeee754<TResult>
    {
        ValidatePairs(TensorViews.VectorLength(groups), TensorViews.VectorLength(values));
        using var labels = new TensorSample<TGroup>(groups);
        using var numbers = new TensorSample<T>(values);
        return CorrelationRatio<TGroup, T, TResult>(labels.Values, numbers.Values);
    }
}
