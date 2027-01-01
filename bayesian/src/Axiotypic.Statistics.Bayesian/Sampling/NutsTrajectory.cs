// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Distributions;

namespace Axiotypic.Statistics.Bayesian.Sampling;

/// <summary>Builds one multinomial No-U-Turn trajectory with a fixed step size and diagonal mass.</summary>
/// <remarks>
/// The trajectory starts with one state. Each expansion tries to add as many states as the path already
/// contains, moving forward or backward in time. A state with energy H has weight exp(−H). The sampler
/// compares the combined weights of the new and existing parts to decide whether to take the new proposal.
/// <para>
/// Doubling and recursive stopping follow
/// <see href="https://jmlr.org/papers/v15/hoffman14a.html">Hoffman and Gelman (2014)</see>, Algorithm 3. As in Stan,
/// a path also stops when a dot product is zero, and every join is also checked from each end to the nearest state
/// across the join. The checks use the displacement between two states, as in Algorithm 3. Stan replaces it with the
/// sum of the momenta, weighted by the inverse mass, so the two can stop at different points. Progressive multinomial
/// selection follows
/// <see href="https://doi.org/10.48550/arXiv.1701.02434">Betancourt (2017)</see>, Appendix A.3.
/// </para>
/// </remarks>
public sealed class NutsTrajectory
{
    internal const int DepthLimit = 30;
    internal const string StepSizeRule = "The step size must be positive and finite. Half the step size must also be positive.";
    internal const string EnergyRule = "The energy threshold must be positive and finite.";

    /// <summary>Configures a trajectory with at most 2^maxDepth − 1 leapfrog steps.</summary>
    public NutsTrajectory(LeapfrogIntegrator integrator, double stepSize, int maxDepth = 10,
        double maxEnergyIncrease = 1000)
    {
        ArgumentNullException.ThrowIfNull(integrator);
        if (!IsValidStepSize(stepSize))
        {
            throw new ArgumentOutOfRangeException(nameof(stepSize), stepSize, StepSizeRule);
        }

        ArgumentOutOfRangeException.ThrowIfLessThan(maxDepth, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(maxDepth, DepthLimit);
        if (!double.IsFinite(maxEnergyIncrease) || maxEnergyIncrease <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(maxEnergyIncrease), maxEnergyIncrease, EnergyRule);
        }

        Integrator = integrator;
        StepSize = stepSize;
        MaxDepth = maxDepth;
        MaxEnergyIncrease = maxEnergyIncrease;
    }

    internal static bool IsValidStepSize(double stepSize) => double.IsFinite(stepSize) && 0.5 * stepSize > 0;

    // The starting state takes no step. Use a long so products with the warm-up count still fit.
    internal static long CompleteSteps(int depth) => (1L << depth) - 1;

    internal static bool IsValidWork(int depth, int steps, NutsTermination termination, int maxDepth)
    {
        var completed = CompleteSteps(depth);
        var extra = steps - completed;
        // An unfinished doubling can attempt up to 2^depth steps. A turn inside it
        // requires a join of two complete subtrees, so it always follows an even number.
        var partial = depth < maxDepth && extra > 0 && extra <= completed + 1;
        return termination switch
        {
            NutsTermination.MaximumDepth => depth == maxDepth && extra == 0,
            NutsTermination.Divergence => partial,
            NutsTermination.Turning => depth > 0 && (extra == 0 || (partial && extra % 2 == 0)),
            _ => false,
        };
    }

    /// <summary>Gets the integrator that owns the input and returned states.</summary>
    public LeapfrogIntegrator Integrator { get; }
    /// <summary>Gets the positive step magnitude used throughout each trajectory.</summary>
    public double StepSize { get; }
    /// <summary>Gets the doubling limit, from one through thirty.</summary>
    public int MaxDepth { get; }
    /// <summary>Gets the largest permitted increase relative to the starting Hamiltonian.</summary>
    /// <remarks>Where a trajectory stops then depends on where it starts, so a limit near one biases the draws.
    /// At the default of 1000 the effect is negligible.</remarks>
    public double MaxEnergyIncrease { get; }

    /// <summary>Draws independent momentum with covariance equal to the mass and builds a new trajectory.</summary>
    /// <remarks>Use this method for successive transitions. The previous evaluation is reused.</remarks>
    public NutsTransition Transition(LeapfrogState previous, IRandomSource rng)
        => Transition(previous, rng, CancellationToken.None);

    /// <summary>Refreshes momentum and checks for cancellation before each attempted leapfrog step.</summary>
    public NutsTransition Transition(LeapfrogState previous, IRandomSource rng, CancellationToken cancellationToken)
        => Transition(previous, rng, null, cancellationToken);

    // Only chain loops may borrow a result until the next transition. Public results stay independent.
    internal NutsTransition Transition(LeapfrogState previous, IRandomSource rng, NutsWorkspace? workspace,
        CancellationToken cancellationToken)
    {
        var start = RefreshMomentum(previous, rng, workspace, cancellationToken);
        try
        {
            return new Expansion(this, rng, start, cancellationToken, workspace).Run();
        }
        finally
        {
            // Drop overflow states and avoid handing out the same state from both the stack and a slot.
            workspace?.Available.Clear();
        }
    }

    internal LeapfrogState RefreshMomentum(LeapfrogState previous, IRandomSource rng)
        => RefreshMomentum(previous, rng, null, CancellationToken.None);

    private LeapfrogState RefreshMomentum(LeapfrogState previous, IRandomSource rng, NutsWorkspace? workspace,
        CancellationToken cancellationToken)
    {
        Validate(previous, rng);
        cancellationToken.ThrowIfCancellationRequested();
        if (workspace is not null && workspace.Integrator != Integrator)
        {
            throw new ArgumentException("The workspace belongs to another integrator.", nameof(workspace));
        }

        // The selection can itself be slot zero. Its current buffer stays intact until commit.
        var start = workspace?.Get(0) ?? new LeapfrogState(Integrator);
        var momentum = start.TrialMomentum;
        NormalDistribution.Standard.Sample(momentum, rng);
        Integrator.ScaleMomentum(momentum);
        return Integrator.WithMomentum(previous, momentum, start);
    }

    /// <summary>Builds from an already refreshed state, preserving the supplied momentum and input buffers.</summary>
    public NutsTransition Build(LeapfrogState start, IRandomSource rng)
    {
        Validate(start, rng);
        return new Expansion(this, rng, start.Copy(), CancellationToken.None).Run();
    }

    private void Validate(LeapfrogState state, IRandomSource rng)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(rng);
        if (state.Integrator != Integrator)
        {
            throw new ArgumentException("The state belongs to another integrator.", nameof(state));
        }
    }

    internal static bool Turns(LeapfrogState left, LeapfrogState right)
    {
        // Stan replaces Δq with M^(-1) ρ, where ρ is the sum of p over every state from left to right. Times the step
        // size, M^(-1) ρ is close to Δq plus half a step at each end, so Stan's rule can let a path run longer.
        // Hoffman and Gelman's test lets a zero dot product pass. This one stops there, as Stan's does.
        // In mass-whitened coordinates the displacement is M^(1/2) Δq and the momentum
        // is M^(-1/2) p. The two factors cancel in each endpoint dot product.
        // Read the spans once. Slices of one length let the compiler drop the bounds checks.
        var from = left.Position;
        var to = right.Position[..from.Length];
        var first = left.Momentum[..from.Length];
        var last = right.Momentum[..from.Length];
        var start = 0.0;
        var end = 0.0;
        for (var i = 0; i < from.Length; i++)
        {
            var distance = to[i] - from[i];
            start += distance * first[i];
            end += distance * last[i];
        }

        return !(start > 0 && end > 0);
    }

    // Keep only the time-ordered ends, the selected point and the log of the total relative weight.
    private readonly record struct Tree(LeapfrogState Left, LeapfrogState Right, LeapfrogState Selected, double LogWeight)
    {
        internal LeapfrogState Edge(bool forward) => forward ? Right : Left;

        // Children are disjoint, but a leaf uses one object for both ends and its selected point.
        // Return each distinct endpoint that the joined tree no longer needs exactly once.
        internal void RecycleExcept(Tree retained, Stack<LeapfrogState> available)
        {
            if (!retained.Contains(Left))
            {
                available.Push(Left);
            }

            if (Right != Left && !retained.Contains(Right))
            {
                available.Push(Right);
            }

            if (Selected != Left && Selected != Right && !retained.Contains(Selected))
            {
                available.Push(Selected);
            }
        }

        private bool Contains(LeapfrogState state) => state == Left || state == Right || state == Selected;
    }

    private ref struct Expansion(NutsTrajectory settings, IRandomSource rng, LeapfrogState start,
        CancellationToken cancellationToken, NutsWorkspace? workspace = null)
    {
        private readonly Stack<LeapfrogState> _available = workspace?.Available ?? new();
        private int _nextSlot = 1;
        // The starting state itself can be recycled after a doubling.
        private readonly (double Total, double Remainder) _initialEnergy = start.Energy;
        private int _steps;
        private double _acceptance;
        private double _increase;
        private NutsTermination _termination = NutsTermination.MaximumDepth;

        internal NutsTransition Run()
        {
            var tree = new Tree(start, start, start, 0);
            var depth = 0;
            while (depth < settings.MaxDepth)
            {
                var forward = rng.NextDouble() < 0.5;
                if (Grow(tree.Edge(forward), depth, forward) is not { } extension)
                {
                    // A stop within the proposed half invalidates that entire half.
                    break;
                }

                var turned = Turns(tree, extension, forward);
                tree = Join(tree, extension, forward, doubling: true);
                depth++;
                if (turned)
                {
                    // This complete doubling is eligible even though the next one is forbidden.
                    _termination = NutsTermination.Turning;
                    break;
                }
            }

            return new NutsTransition(tree.Selected, _termination, depth, _steps, _acceptance / _steps, _increase);
        }

        private Tree? Grow(LeapfrogState edge, int depth, bool forward)
        {
            if (depth == 0)
            {
                return Step(edge, forward);
            }

            if (Grow(edge, depth - 1, forward) is not { } first ||
                Grow(first.Edge(forward), depth - 1, forward) is not { } second)
            {
                return null;
            }

            // A turn discards the pair, so there is nothing to select.
            if (Turns(first, second, forward))
            {
                _termination = NutsTermination.Turning;
                return null;
            }

            return Join(first, second, forward, doubling: false);
        }

        // Two halves can each stop just short of a turn. Their join can then span a whole period, with ends
        // that move apart again. The checks from each end to the nearest state of the other half catch this.
        // Call this before Join, which recycles the inner ends.
        private static bool Turns(Tree first, Tree second, bool forward)
        {
            var (left, right) = forward ? (first, second) : (second, first);
            return NutsTrajectory.Turns(left.Left, right.Right) || NutsTrajectory.Turns(left.Left, right.Left)
                || NutsTrajectory.Turns(left.Right, right.Right);
        }

        private Tree? Step(LeapfrogState edge, bool forward)
        {
            _steps++;
            if (!_available.TryPop(out var next))
            {
                next = workspace?.Get(_nextSlot++) ?? new LeapfrogState(settings.Integrator);
            }

            edge.CopyTo(next);
            var size = forward ? settings.StepSize : -settings.StepSize;
            cancellationToken.ThrowIfCancellationRequested();
            var error = settings.Integrator.TryStep(next, size)
                ? next.EnergyChange(_initialEnergy) : double.PositiveInfinity;
            if (!double.IsFinite(error))
            {
                _increase = double.PositiveInfinity;
                _termination = NutsTermination.Divergence;
                return null;
            }

            _acceptance += Math.Exp(Math.Min(0, -error));
            _increase = Math.Max(_increase, error);
            if (error > settings.MaxEnergyIncrease)
            {
                _termination = NutsTermination.Divergence;
                return null;
            }

            return new Tree(next, next, next, -error);
        }

        private Tree Join(Tree first, Tree second, bool forward, bool doubling)
        {
            // Inside a fresh subtree sample in proportion to the two weights. When doubling
            // the trajectory, bias toward the new half with min(1, new / old).
            var peak = Math.Max(first.LogWeight, second.LogWeight);
            var a = Math.Exp(first.LogWeight - peak);
            var b = Math.Exp(second.LogWeight - peak);
            var probability = doubling ? Math.Exp(Math.Min(0, second.LogWeight - first.LogWeight)) : b / (a + b);
            var selected = rng.NextDouble() < probability ? second.Selected : first.Selected;
            var combined = new Tree(forward ? first.Left : second.Left, forward ? second.Right : first.Right,
                selected, peak + Math.Log(a + b));
            first.RecycleExcept(combined, _available);
            second.RecycleExcept(combined, _available);
            return combined;
        }
    }
}
