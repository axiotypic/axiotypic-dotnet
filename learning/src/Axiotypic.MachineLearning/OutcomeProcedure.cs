// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.MachineLearning;

/// <summary>Builds and scores everything that depends on the outcomes, for <c>Validation.TestPermutedOutcomes</c>.</summary>
/// <remarks>Use the supplied outcomes for every fit, score, choice and split. A split built outside the procedure
/// from the original outcomes would make the test invalid, and the test cannot detect that. With several workers,
/// calls run at the same time.</remarks>
/// <param name="outcomes">One outcome per source row. Each call gets its own copy.</param>
/// <param name="options">The run seed, which is the same for every call, and a limit of one worker.</param>
/// <param name="cancellationToken">The token of the whole test.</param>
/// <returns>The score to compare. NaN means that it is undefined.</returns>
public delegate double OutcomeProcedure(double[] outcomes, FitOptions options, CancellationToken cancellationToken);
