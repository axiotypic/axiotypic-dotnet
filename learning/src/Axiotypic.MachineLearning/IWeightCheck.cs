// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.MachineLearning;

// If a pipeline cannot fit with weights, name the step that refused them.
internal interface IWeightCheck
{
    object Step { get; }
}
