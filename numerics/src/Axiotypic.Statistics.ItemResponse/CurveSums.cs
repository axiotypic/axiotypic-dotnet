// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.ItemResponse;

/// <summary>
/// The derivatives for the two values of one curve of ability, summed over its people. The information is what the answers
/// would hold if each person's ability were known.
/// </summary>
internal readonly record struct CurveSums(double FirstGradient, double SecondGradient, double FirstInformation,
    double CrossInformation, double SecondInformation);
