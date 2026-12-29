// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Regression;

/// <summary>A joint Wald test. A null denominator denotes the asymptotic chi-squared reference.</summary>
/// <remarks>
/// See section A.2.1 of <see href="https://grodri.github.io/glms/notes/a1.pdf">Rodríguez (2001)</see> for the chi-squared
/// test, and section 2.3 of <see href="https://grodri.github.io/glms/notes/c2.pdf">Rodríguez (2007)</see> for the F test.
/// </remarks>
public readonly record struct WaldTestResult(double Statistic, int NumeratorDegreesOfFreedom,
    int? DenominatorDegreesOfFreedom, double PValue);
