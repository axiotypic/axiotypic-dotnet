// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.MachineLearning.Trees;

// A model and the run that trained it, which can still predict other rows of the table.
internal readonly record struct TableFit<TModel>(TModel Model, BoostingRun Run, int Trees);
