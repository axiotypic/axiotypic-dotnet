// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

public sealed partial class UpdatedPosterior
{
    internal UpdatedPosterior(SavedDraws saved, UpdateDiagnostics diagnostics) : base(saved) =>
        UpdateDiagnostics = diagnostics;
}
