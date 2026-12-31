// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Values.FSharp.Tests.MissingValueTests

open System
open System.Text.Json
open Axiotypic.Values
open Xunit

// The example in the README of Axiotypic.Values.
type Card = { Title: Label; Category: Tag option; Contact: EmailAddress }

let private validate card =
    [
        if not card.Title.IsInitialized then "A card needs a title."
        if card.Contact.IsEmpty then "A card needs a contact."
    ]

let private card = { Title = Label "Writing card"; Category = None; Contact = EmailAddress "ada@example.org" }

[<Fact>]
let ``a missing optional value is null in JSON and reads back`` () =
    let json = JsonSerializer.Serialize card
    Assert.Equal("""{"Title":"Writing card","Category":null,"Contact":"ada@example.org"}""", json)
    Assert.Equal(card, JsonSerializer.Deserialize<Card> json)

    let withCategory = { card with Category = Some(Tag "writing-card") }

    Assert.Equal(withCategory, JsonSerializer.Deserialize<Card>(JsonSerializer.Serialize withCategory))

[<Fact>]
let ``a required value is checked separately from its syntax`` () =
    Assert.Empty(validate card)

    let parsed, contact = EmailAddress.TryParse(" ", null)
    Assert.True(parsed)
    let blank = { card with Contact = contact }
    Assert.Equal<string list>([ "A card needs a contact." ], validate blank)
    Assert.Equal(blank, JsonSerializer.Deserialize<Card>(JsonSerializer.Serialize blank))

    let untitled = { card with Title = Label.Empty }
    Assert.Equal<string list>([ "A card needs a title." ], validate untitled)

    Assert.Throws<InvalidOperationException>(fun () -> JsonSerializer.Serialize untitled |> ignore) |> ignore
