// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Typography.FSharp.Tests.DejaVuSansTests

open Axiotypic.Typography.Fonts
open Xunit

[<Fact>]
let ``The default face needs no file from the caller`` () =
    let face = DejaVuSans.Regular

    Assert.Equal(2048, face.UnitsPerEm)
    Assert.NotEmpty(face.GetOutline(36).Segments)
