// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian.FSharp

open System

// The functions of the Array module name their own parameter for a null array. These name the caller's.
module internal Arguments =
    let required name (value: 'T) =
        ArgumentNullException.ThrowIfNull(box value, name)
        value

    let copy name (values: 'T array) = Array.copy (required name values)
