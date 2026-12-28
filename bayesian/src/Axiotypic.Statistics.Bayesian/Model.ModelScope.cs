// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

public sealed partial class Model
{
    /// <summary>Gets a construction scope over this graph with no name prefix.</summary>
    public ModelScope Root => new(this, string.Empty);

    /// <summary>Starts a named component on this graph.</summary>
    public ModelScope Scope(string segment) => Root.Scope(segment);
}
