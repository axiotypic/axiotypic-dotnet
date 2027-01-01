// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

/// <summary>The survival curve of observed times until an event, with one for each dataset simulated from the model.</summary>
/// <remarks>
/// Compare the curves only up to <see cref="SurvivalCurve.LastTime"/> of <see cref="Observed"/>. The simulated curves go
/// on to the last simulated event, but nobody was followed for so long. A check with posterior draws uses the
/// observations twice, for fitting and for checking.
/// <para>
/// The simulated curves show the spread for complete data. The observed curve rests on fewer people once some have left,
/// so it varies more, and can lie outside that spread although the model is right.
/// </para>
/// </remarks>
public sealed class SurvivalCheck
{
    private readonly VariableDraws _response;
    private readonly bool[] _hadEvent;

    internal SurvivalCheck(string name, SurvivalCurve observed, Predictions simulations, CancellationToken token)
    {
        Name = name;
        Observed = observed;
        Simulations = simulations;
        _response = simulations[name];
        _hadEvent = new bool[_response.Length];
        Array.Fill(_hadEvent, true);

        // A distribution such as Normal can give negative times even if every observed time is positive.
        for (var chain = 0; chain < simulations.Chains; chain++)
        {
            for (var draw = 0; draw < simulations.Draws; draw++)
            {
                token.ThrowIfCancellationRequested();
                if (HasSimulation(chain, draw) && _response.Row(chain, draw).ContainsAnyInRange(double.MinValue, -double.Epsilon))
                {
                    throw new InvalidOperationException($"The model simulated a negative time for '{name}' at chain {chain}, " +
                        $"draw {draw}. Use a distribution of positive times, such as Weibull.");
                }
            }
        }
    }

    /// <summary>Gets the name of the response.</summary>
    public string Name { get; }

    /// <summary>Gets the curve of the observed data, which allows for people who left before they had the event.</summary>
    public SurvivalCurve Observed { get; }

    /// <summary>Gets the simulations, including the original parameter draws, seed and weights.</summary>
    public Predictions Simulations { get; }

    /// <summary>
    /// Returns whether a draw has a simulated dataset. Draws with zero weight have none, and only reweighted draws can have
    /// zero weight.
    /// </summary>
    /// <param name="chain">The zero-based chain.</param>
    /// <param name="draw">The zero-based draw in the chain.</param>
    /// <exception cref="ArgumentOutOfRangeException">There is no such chain or draw.</exception>
    public bool HasSimulation(int chain, int draw)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual((uint)chain, (uint)Simulations.Chains, nameof(chain));
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual((uint)draw, (uint)Simulations.Draws, nameof(draw));
        return !Simulations.Source.SkipPrediction(chain, draw, simulate: true);
    }

    /// <summary>Calculates the curve of the dataset simulated at one draw, in which everyone has the event.</summary>
    /// <remarks>The result is not stored, so keep it if you need it more than once.</remarks>
    /// <param name="chain">The zero-based chain.</param>
    /// <param name="draw">The zero-based draw in the chain.</param>
    /// <exception cref="ArgumentOutOfRangeException">There is no such chain or draw.</exception>
    /// <exception cref="InvalidOperationException">The draw has zero weight, so nothing was simulated.</exception>
    public SurvivalCurve GetSimulated(int chain, int draw)
    {
        return HasSimulation(chain, draw)
            ? SurvivalCurve.KaplanMeier(_response.Row(chain, draw), _hadEvent)
            : throw new InvalidOperationException($"Draw {draw} of chain {chain} has zero weight, so '{Name}' has no simulation.");
    }
}
