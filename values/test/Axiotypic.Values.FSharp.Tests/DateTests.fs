// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Values.FSharp.Tests.DateTests

open System
open System.Globalization
open System.Linq
open Axiotypic.Values
open Xunit

// The examples in the README of Axiotypic.Values.
let private describe (text: string) =
    match YearDate.TryParse(text, CultureInfo.InvariantCulture) with
    | true, date when date.IsEmpty -> "empty"
    | true, date when date.HasYearOnly -> $"year {date}"
    | true, date -> $"date {date}"
    | _ ->
        match DateMonthOnly.TryParse(text, CultureInfo.InvariantCulture) with
        | true, month -> $"month {month}"
        | _ -> $"invalid {text}"

let private ageOn (date: DateOnly) (birth: YearDate) =
    birth.FullDate
    |> Option.ofNullable
    |> Option.map (fun born ->
        let age = DateMonthOnly date - DateMonthOnly born
        if date.Day < born.Day then age.AddMonths -1 else age)

[<Fact>]
let ``a month is made from a year and a month`` () =
    let month = DateMonthOnly(2024, 2)
    Assert.Equal<DateMonthOnly>(DateMonthOnly(DateOnly(2024, 2, 29)), month)
    Assert.Equal(DateOnly(2024, 2, 1), month.StartOfMonth)

    let error = Assert.Throws<ArgumentOutOfRangeException>(fun () -> DateMonthOnly(2024, 13) |> ignore)
    Assert.Equal("month", error.ParamName)

[<Fact>]
let ``an import keeps a date, a month or a year as it is written`` () =
    let texts = [ "2024-05-17"; "2024-05"; "2024"; ""; "2023-02-29" ]
    let expected = [ "date 2024-05-17"; "month 2024-05"; "year 2024"; "empty"; "invalid 2023-02-29" ]
    Assert.Equal<string list>(expected, List.map describe texts)

[<Fact>]
let ``a join on the full date matches only a full date`` () =
    let people = [ "Ada", YearDate(2024, 1, 1); "Ben", YearDate 2024; "Cy", YearDate.Empty ]
    let visits = [ DateOnly(2024, 1, 1), "Clinic A"; DateOnly(1, 1, 1), "Clinic B" ]

    let seenAtBirth =
        people.Join(
            visits,
            (fun (_, birth: YearDate) -> birth.FullDate),
            (fun (date, _) -> Nullable date),
            (fun (name, _) _ -> name)
        )

    Assert.Equal<string>([ "Ada" ], seenAtBirth)

[<Fact>]
let ``an age needs a full birth date`` () =
    let date = DateOnly(2024, 3, 31)
    Assert.Equal(Some(AgeInMonths 2), ageOn date (YearDate(2024, 1, 1)))
    Assert.Equal(Some(AgeInMonths 48), ageOn (DateOnly(2024, 2, 29)) (YearDate(2020, 2, 29)))
    Assert.Equal(None, ageOn date (YearDate 2024))
    Assert.Equal(None, ageOn date YearDate.Empty)
