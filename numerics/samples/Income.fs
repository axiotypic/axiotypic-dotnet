// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Income

open Axiotypic.DataFrames

// Each line runs from January through December.
let monthly =
    Array.concat
        [
            [| 344.; 351.; 403.; 401.; 425.; 392.; 341.; 336.; 403.; 426.; 452.; 535. |]
            [| 347.; 371.; 425.; 390.; 415.; 387.; 325.; 338.; 421.; 423.; 469.; 530. |]
            [| 326.; 351.; 408.; 398.; 421.; 372.; 332.; 320.; 417.; 426.; 460.; 556. |]
            [| 319.; 353.; 419.; 403.; 427.; 403.; 355.; 350.; 444.; 439.; 454.; 564. |]
            [| 363.; 366.; 431.; 422.; 425.; 400.; 355.; 345.; 437.; 451.; 472.; 562. |]
        ]
    |> Series.Create
