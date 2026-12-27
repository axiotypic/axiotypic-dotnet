// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Runtime.CompilerServices;

namespace Axiotypic.Bayesian;

public closed partial class ParameterDraws
{
    /// <summary>Evaluates an approximate curve at new inputs for every joint draw, without the model.</summary>
    /// <inheritdoc cref="PredictCurve(string, ReadOnlySpan{double}, CancellationToken)" path="/returns|/remarks"/>
    public Predictions PredictCurve(string name, ReadOnlySpan<double> inputs) =>
        PredictCurve(name, inputs, CancellationToken.None);

    /// <summary>Evaluates an approximate curve at new inputs for every joint draw, without the model.</summary>
    /// <param name="name">The name that declared the curve. The draws must hold name.coefficients.</param>
    /// <param name="inputs">Any inputs in the interval of the curve, in any order and with repeats.</param>
    /// <param name="cancellationToken">Stops the calculation.</param>
    /// <returns>One variable with the name of the curve and one element per input. It keeps the order and the weights of
    /// the draws. An excluded draw has NaN.</returns>
    /// <remarks>Each draw gives one whole curve, so differences and areas between inputs have the right uncertainty. At an
    /// input that the model used, the value equals the fitted one bit for bit on the same machine.</remarks>
    /// <exception cref="ArgumentException">The draws do not hold the curve, or there are no inputs.</exception>
    /// <exception cref="ArgumentOutOfRangeException">An input is not a number or lies outside the interval, or there are too
    /// many distinct inputs for one array of basis functions.</exception>
    /// <exception cref="OperationCanceledException">The token was canceled, before the call or during it.</exception>
    public Predictions PredictCurve(string name, ReadOnlySpan<double> inputs, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var coefficients = CurveCoefficients(name);
        return EvaluateCurve(name, coefficients, new CurvePoints(coefficients.Dimension!.Basis!, inputs), cancellationToken);
    }

    internal Predictions EvaluateCurve(string name, VariableDraws coefficients, CurvePoints points,
        CancellationToken cancellationToken)
    {
        var count = points.RowCount;
        var variable = new VariableDraws(Chains, Draws, name, count, new Dimension("query", count), null, true);
        var vector = new double[coefficients.Length];
        var values = new double[count];
        for (var chain = 0; chain < Chains; chain++)
        {
            for (var draw = 0; draw < Draws; draw++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (SkipPrediction(chain, draw, simulate: false))
                {
                    variable.MarkExcluded(chain, draw);
                    continue;
                }

                coefficients.CopyFittedInput(chain, draw, vector);
                points.Evaluate(vector, values);
                variable.Store(chain, draw, values, ParameterTransform.Identity);
            }
        }

        return new Predictions(this, null, [variable]);
    }

    /// <summary>Evaluates an approximate curve at new inputs of any number type, after converting them to doubles.</summary>
    /// <inheritdoc cref="PredictCurve(string, ReadOnlySpan{double})"/>
    [OverloadResolutionPriority(-1)]
    public Predictions PredictCurve<T>(string name, ReadOnlySpan<T> inputs) where T : struct, INumberBase<T> =>
        PredictCurve(name, inputs, CancellationToken.None);

    /// <summary>Evaluates an approximate curve at new inputs of any number type, after converting them to doubles.</summary>
    /// <inheritdoc cref="PredictCurve(string, ReadOnlySpan{double}, CancellationToken)"/>
    [OverloadResolutionPriority(-1)]
    public Predictions PredictCurve<T>(string name, ReadOnlySpan<T> inputs, CancellationToken cancellationToken)
        where T : struct, INumberBase<T>
    {
        cancellationToken.ThrowIfCancellationRequested();
        return PredictCurve(name, NumericValues.ToDoubles(inputs, nameof(inputs)), cancellationToken);
    }

    internal VariableDraws CurveCoefficients(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        var full = name + Model.CoefficientSuffix;
        var variable = FindVariable(full)
            ?? throw new ArgumentException($"The draws do not hold '{full}'. Give the name of an approximate curve, " +
                "and keep its coefficients.", nameof(name));
        return variable.Dimension is { HoldsCoefficients: true } ? variable
            : throw new ArgumentException($"'{full}' does not hold the coefficients of an approximate curve.", nameof(name));
    }
}

public sealed partial class UpdateModel
{
    /// <summary>Rebuilds an approximate curve from the current joint draw, at the inputs of new observations.</summary>
    /// <param name="name">The name that declared the curve. The source draws must hold name.coefficients.</param>
    /// <param name="inputs">One input per new row, inside the interval of the curve. The fit need not have used them.</param>
    /// <remarks>
    /// The curve stays the one that was fitted. New observations change the weights of the draws and add no freedom to the
    /// curve. To use the curve again after this update, retain its coefficients with <see cref="RetainAll"/> or
    /// <c>Retain(name + ".coefficients")</c>.
    /// </remarks>
    /// <exception cref="ArgumentException">The source draws do not hold the curve, or there are no inputs.</exception>
    /// <exception cref="ArgumentOutOfRangeException">An input is not a number or lies outside the interval, or there are too
    /// many distinct inputs for one array of basis functions.</exception>
    public ApproximateGaussianProcess FittedCurve(string name, ReadOnlySpan<double> inputs)
    {
        var variable = _source.CurveCoefficients(name);
        var basis = variable.Dimension!.Basis!;
        var points = new CurvePoints(basis, inputs);
        return new ApproximateGaussianProcess(basis, Fitted(variable.Name), points);
    }

    /// <summary>Rebuilds an approximate curve at inputs of any number type, after converting them to doubles.</summary>
    /// <inheritdoc cref="FittedCurve(string, ReadOnlySpan{double})"/>
    [OverloadResolutionPriority(-1)]
    public ApproximateGaussianProcess FittedCurve<T>(string name, ReadOnlySpan<T> inputs) where T : struct, INumberBase<T> =>
        FittedCurve(name, NumericValues.ToDoubles(inputs, nameof(inputs)));
}
