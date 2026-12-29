// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.MachineLearning;

/// <summary>The inclusive time boundaries of one forward split.</summary>
/// <typeparam name="T">The type of the source times.</typeparam>
/// <param name="TrainingStart">The first time used for fitting.</param>
/// <param name="TrainingEnd">The last time used for fitting.</param>
/// <param name="TestStart">The first time predicted.</param>
/// <param name="TestEnd">The last time predicted.</param>
public readonly record struct ForwardWindow<T>(T TrainingStart, T TrainingEnd, T TestStart, T TestEnd);
