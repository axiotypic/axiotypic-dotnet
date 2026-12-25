// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Plot.FSharp

open System.Collections.Immutable
open System.Numerics.Tensors
open Axiotypic.Plot

/// Makes columns, which are a figure's own copy of the caller's data.
[<RequireQualifiedAccess>]
module Column =
    /// Copies an array. A later change to the array does not change the column.
    val ofArray: values: 'T array -> Column<'T> when 'T: not null

    /// Keeps the storage of an immutable array, with no copy.
    val ofImmutableArray: values: ImmutableArray<'T> -> Column<'T> when 'T: not null

    /// Copies an array, with a flag for each value that is true if it is present. A value with a false flag is
    /// copied, but comparing and plotting the column ignore it. A value such as NaN is missing even with a true flag. Raises
    /// ArgumentException for different lengths.
    val ofMasked: present: bool array -> values: 'T array -> Column<'T> when 'T: not null

    /// Copies an array of options. None is a missing value.
    val ofOptions: values: 'T option array -> Column<'T> when 'T: not null

    /// Copies an array of value options. ValueNone is a missing value.
    val ofValueOptions: values: 'T voption array -> Column<'T> when 'T: not null

    /// Copies the values of a tensor with one dimension, in order. The tensor can skip or repeat storage. Raises
    /// ArgumentException for another number of dimensions.
    val ofTensor: values: inref<ReadOnlyTensorSpan<'T>> -> Column<'T> when 'T: not null
