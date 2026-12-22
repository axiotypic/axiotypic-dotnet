// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Typography.FSharp.Tests.AssemblyTests

open System.Reflection
open Xunit

[<Fact>]
let ``The library needs no F# runtime`` () =
    let library = Assembly.Load "Axiotypic.Typography"

    Assert.DoesNotContain(library.GetReferencedAssemblies(), (fun reference -> reference.Name = "FSharp.Core"))
