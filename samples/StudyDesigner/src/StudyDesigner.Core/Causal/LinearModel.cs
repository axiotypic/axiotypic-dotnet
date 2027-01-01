// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using Axiotypic.Causal;
using Axiotypic.Numerics.LinearAlgebra;

namespace StudyDesigner.Core.Causal;

/// <summary>
/// What the effects on the arrows say about the data. Each variable is a sum of its causes, times their effects, and of chance.
/// Each has variance 1, so an effect counts in standard deviations.
/// </summary>
internal sealed class LinearModel
{
    // A variable that its causes explain completely would make some analyses impossible.
    private const double SmallestChance = 0.001;

    private readonly ImmutableArray<int> _order;
    private readonly Dictionary<int, int> _places;
    private readonly NumericMatrix<double> _covariance;

    private LinearModel(ImmutableArray<int> order)
    {
        _order = order;
        _places = order.Select((id, place) => (id, place)).ToDictionary(pair => pair.id, pair => pair.place);
        _covariance = new(order.Length, order.Length);
    }

    /// <summary>Creates the model.</summary>
    /// <param name="graph">The graph.</param>
    /// <param name="dag">The same graph for the library.</param>
    /// <param name="problem">The first variable whose causes explain more than all of it, and the share they explain.</param>
    /// <returns>The model, or null if no data can have these effects.</returns>
    public static LinearModel? Create(CausalGraph graph, Dag dag, out (int Variable, double Explained)? problem)
    {
        var model = new LinearModel([.. dag.TopologicalOrder.Select(variable => graph.Find(variable.Id).Id)]);
        problem = null;
        foreach (var id in model._order)
        {
            var explained = model.Explain(graph, id);
            model._covariance[model._places[id], model._places[id]] = 1;
            if (explained > 1 - SmallestChance)
            {
                problem = (id, explained);
                return null;
            }
        }

        return model;
    }

    /// <summary>
    /// The graph of a study in which chance alone decides a variable, with the same spread as before. Everything else works as it
    /// did. A variable that follows from it can then have another spread, so each effect is in the standard deviations of the new
    /// study.
    /// </summary>
    /// <param name="graph">The graph of this model.</param>
    /// <param name="variable">The variable that chance decides.</param>
    /// <returns>The graph, or null in the rare case that an effect is too large for it.</returns>
    public CausalGraph? LeaveToChance(CausalGraph graph, int variable)
    {
        var changed = graph.RemoveCauses(variable);
        var model = new LinearModel(_order);
        foreach (var id in _order)
        {
            var chance = id == variable ? 1 : 1 - Explain(graph, id);
            model._covariance[_places[id], _places[id]] = model.Explain(changed, id) + chance;
        }

        foreach (var arrow in changed.Arrows)
        {
            // Six decimals are enough for the size of a study, and people can read them in a program or a file.
            var effect = double.Round(arrow.Effect * model.GetSpread(arrow.From) / model.GetSpread(arrow.To), 6);
            if (double.Abs(effect) > CausalGraph.LargestEffect)
            {
                return null;
            }

            changed = changed.SetEffect(arrow.From, arrow.To, effect);
        }

        return changed;
    }

    /// <summary>What a linear regression finds in a very large study.</summary>
    /// <param name="cause">The variable whose coefficient is the answer.</param>
    /// <param name="outcome">The variable that the regression explains.</param>
    /// <param name="adjusted">The other variables in the regression.</param>
    /// <returns>
    /// The coefficient, and the spread of the outcome divided by the spread of the cause, both after the regression has used the
    /// other variables. The standard error is this ratio divided by the square root of the size.
    /// </returns>
    public (double Coefficient, double Spread) Regress(int cause, int outcome, IReadOnlyCollection<int> adjusted)
    {
        int[] ids = [.. adjusted, cause, outcome];
        var matrix = new NumericMatrix<double>(ids.Length, ids.Length);
        for (var row = 0; row < ids.Length; row++)
        {
            for (var column = 0; column < ids.Length; column++)
            {
                matrix[row, column] = GetCovariance(ids[row], ids[column]);
            }
        }

        // The last two rows of the Cholesky factor hold what is left of the cause and the outcome after the other variables.
        var factor = CholeskyFactorization.Create(matrix.AsReadOnlyTensorSpan()).GetL();
        var last = ids.Length - 1;
        var left = factor[last - 1, last - 1];
        return (factor[last, last - 1] / left, factor[last, last] / left);
    }

    // Fills in the covariances of a variable with the ones before it, which include its causes. The result is the variance that
    // the causes explain.
    private double Explain(CausalGraph graph, int id)
    {
        var causes = graph.Arrows.Where(arrow => arrow.To == id).ToList();
        foreach (var other in _order.TakeWhile(other => other != id))
        {
            var covariance = causes.Sum(arrow => arrow.Effect * GetCovariance(arrow.From, other));
            _covariance[_places[id], _places[other]] = covariance;
            _covariance[_places[other], _places[id]] = covariance;
        }

        return causes.Sum(arrow => arrow.Effect * GetCovariance(id, arrow.From));
    }

    private double GetSpread(int id) => double.Sqrt(GetCovariance(id, id));

    private double GetCovariance(int first, int second) => _covariance[_places[first], _places[second]];
}
