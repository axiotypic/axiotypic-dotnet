# Axiotypic.Outcomes

Return a C# union that names each way an operation can end. The compiler then warns a caller that misses a case.

```csharp
using Axiotypic.Notifications;
using Axiotypic.Outcomes;

public sealed record OrderFound(int Id, decimal Total) : SuccessfulOutcome;

public partial union GetOrderOutcome(OrderFound, NotFoundOutcome, AccessDeniedOutcome) : IOutcomeUnion;

public static class Orders
{
    public static GetOrderOutcome Get(int id) => id == 1
        ? new OrderFound(1, 25m) { Notifications = [Notification.Warning("SHOP100003", "The price has changed.")] }
        : new NotFoundOutcome();

    public static string Describe(GetOrderOutcome outcome) => outcome switch
    {
        OrderFound order => $"Order {order.Id}: {order.Total}",
        NotFoundOutcome => "No such order",
        AccessDeniedOutcome => "Not allowed",
        null => throw new InvalidOperationException("Empty outcome."),
    };
}
```

Unions need C# 15, the default language version for `net11.0`.

## Cases

Each case is a sealed record that inherits `SuccessfulOutcome` or `UnsuccessfulOutcome`. Declare your own, or
use the shared failures:

- `ValidationFailedOutcome`
- `InvalidRequestOutcome`
- `NotFoundOutcome`
- `AccessDeniedOutcome`
- `ConflictOutcome`
- `ServiceUnavailableOutcome`

Every case carries a list of [notifications](https://github.com/axiotypic/axiotypic-dotnet/blob/main/outcomes/src/Axiotypic.Notifications/README.md).
A successful case can hold warnings but not errors: giving it one throws an `ArgumentException`.

Every case also gets a new `ResultId`, which counts in equality. Two calls to `new NotFoundOutcome()` therefore
return outcomes that are not equal. A copy made with `with` keeps the `ResultId`. To compare only the case, use a type
pattern such as `is NotFoundOutcome`.

## The common view

For a `partial` union that implements `IOutcomeUnion`, the generator in this package adds `AsOutcome`, unless the union
declares it. It returns the selected case as an `Outcome`, so shared code can read `IsSuccess` and `Notifications`
without knowing the union. A `default` union has no case, and `AsOutcome` throws an `InvalidOperationException` for it.

The generator checks the cases of every union that implements the contract, even one that declares `AsOutcome`.

Map an outcome to a response type before you send it to a client. `JsonSerializer` writes a union as its selected
case, with the `ResultId` and every notification, and cannot read a union of several records back. It can read a single
case, but do not use that for JSON from outside your program. A list of notifications that the case does not allow then
causes an `ArgumentException`, not a `JsonException`.

| Diagnostic | Meaning |
| --- | --- |
| `AXOG0001` | The union needs an `AsOutcome`, but it or a type that contains it is not `partial`, or is `file`-scoped |
| `AXOG0002` | A case is not a sealed record that inherits the success or failure base |

## Use your own contract

To generate `AsOutcome` for other types, set these MSBuild properties to their metadata names:

| Property | Default |
| --- | --- |
| `OutcomeUnionContract` | `Axiotypic.Outcomes.IOutcomeUnion` |
| `OutcomeUnionSuccessBase` | `SuccessfulOutcome` in the contract's namespace |
| `OutcomeUnionFailureBase` | `UnsuccessfulOutcome` in the contract's namespace |

The contract must declare or inherit an `AsOutcome` property. The generator then ignores unions that implement
only `Axiotypic.Outcomes.IOutcomeUnion`.
