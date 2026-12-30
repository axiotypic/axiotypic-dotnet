// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

public sealed partial class Model
{
    /// <summary>Calculates one quantity at every joint draw of an existing fit or prior, such as a ratio or a difference.</summary>
    /// <param name="source">
    /// Draws from this model. They can come from the prior or a fit, an update or a selection of them, or a saved file.
    /// </param>
    /// <param name="name">A label for the result. It can equal a name in the model.</param>
    /// <param name="value">An expression of the parameters of this model.</param>
    /// <param name="dimension">The elements, or null to keep any group keys of the expression.</param>
    /// <param name="cancellationToken">Cancels the calculation.</param>
    /// <returns>One value per element, chain and draw, in the order of the source and with its weights.</returns>
    /// <remarks>
    /// Use this for a question that comes up after the fit. It gives the same values as <see cref="Deterministic"/>, but
    /// it leaves the model unchanged and calculates no response. It therefore works even if a response has no mean, as after
    /// <see cref="ObserveLogLikelihoods"/>.
    /// <para>
    /// The draws must contain every parameter of the model, even those that the expression does not use. A draw that an
    /// update ruled out gets NaN, which summaries ignore.
    /// </para>
    /// </remarks>
    /// <example>
    /// A standard deviation and a mean have independent priors. Uniform values from 1 to 2 have mean 1.5 and their
    /// reciprocals have mean ln(2), so the mean ratio should be near 1.5 × 0.693 = 1.040.
    /// <code language="csharp">
    /// using Axiotypic.Statistics.Bayesian;
    /// var model = new Model();
    /// var mu = model.Parameter("mu", new Uniform(1, 2));
    /// var sd = model.Parameter("sd", new Uniform(1, 2));
    /// var draws = model.SamplePrior(10_000, 42);
    /// var ratio = model.Calculate(draws, "ratio", sd / mu);
    /// System.Console.WriteLine(ratio.Summary().Mean);
    /// </code>
    /// <code language="fsharp">
    /// open Axiotypic.Statistics.Bayesian
    ///
    /// let model = Model()
    /// let mu = model.Parameter("mu", Uniform(1., 2.))
    /// let sd = model.Parameter("sd", Uniform(1., 2.))
    /// let draws = model.SamplePrior(10_000, 42UL)
    /// let ratio = model.Calculate(draws, "ratio", sd / mu)
    /// printfn "%g" (ratio.Summary().Mean)
    /// </code>
    /// </example>
    /// <exception cref="ArgumentException">
    /// The expression belongs to another model, the name is blank, or the dimension does not match the expression. Or the
    /// draws do not match the model, omit a parameter or come from a fit with another density.
    /// </exception>
    /// <exception cref="ArithmeticException">A value is not finite.</exception>
    /// <exception cref="InvalidOperationException">The model has no parameters or no log density.</exception>
    public VariableDraws Calculate(ParameterDraws source, string name, Expr value, Dimension? dimension = null,
        CancellationToken cancellationToken = default)
        => Compile().Calculate(source, name, value, dimension, cancellationToken);

    // Checks a calculation and its chosen dimension. Returns the dimension to record with the values.
    internal static Dimension? CheckCalculation(object? owner, Expr value, Dimension? dimension)
    {
        ArgumentNullException.ThrowIfNull(value);
        if (value.Owner is not null && value.Owner != owner)
        {
            throw new ArgumentException("Use an expression from this model.", nameof(value));
        }

        if (dimension is not null && dimension.Length != value.Length)
        {
            throw new ArgumentException("The output must have as many elements as its dimension.", nameof(dimension));
        }

        if (dimension?.Groups is { } groups && (value.GroupDimension is null || !groups.SharesLevels(value.GroupDimension.Groups!)))
        {
            throw new ArgumentException("The output belongs to a different group dimension.", nameof(dimension));
        }

        if (dimension?.ElementNames is not null && new ElementOrders(value).Reorders(dimension))
        {
            throw new ArgumentException("A parameter or a calculation in the expression has the same element names in another order. " +
                "Use the same order, or change the order of the values with Functions.Gather.", nameof(dimension));
        }

        return Dimension.ForRecord(dimension ?? value.GroupDimension, value.Dimension);
    }
}
