# Axiotypic.Collections

Lists, sets and dictionaries that can compare their contents, read-only wrappers, and a pooled array builder.

| Holds               | Can change                      | Read-only                                               | Two are equal when              |
| ------------------- | ------------------------------- | ------------------------------------------------------- | ------------------------------- |
| A list              | `ListCollection<T>`             | `ReadOnlyListCollection<T>`                             | they are the same object        |
| A list              | `ValueList<T>`                  | `ReadOnlyValueList<T>`                                  | their items match in order      |
| A set               | `WrappedSet<T>`                 | `ReadOnlyWrappedSet<T>`                                 | they are the same object        |
| A set               | `ValueSet<T>`                   | `ReadOnlyValueSet<T>`                                   | their items and comparers match |
| A dictionary        | `ValueDictionary<TKey, TValue>` | `ReadOnlyValueDictionary<TKey, TValue>`                 | their entries match             |
| A sorted dictionary |                                 | `ReadOnlySortedValueDictionary<TKey, TValue>`           | their entries match             |
| A list with keys    |                                 | `ReadOnlyKeyedCollection<TKey, TItem>`                  | they are the same object        |
| A list with keys    |                                 | `ReadOnlyKeyedValueCollection<TKey, TValue>` (abstract) | their items match in order      |

```csharp
using Axiotypic.Collections.Generic;

ValueSet<int> left = [1, 2, 2];
ValueSet<int> right = [2, 1];
Console.WriteLine(left == right); // True

var items = new WrappedSet<int>();
var view = items.AsReadOnly();
items.Add(42);
Console.WriteLine(view.Contains(42)); // True
```

## Choose a type

Start with the types that come with .NET. Use one from this package when you need what the table names. In this page, a
value collection is any list, set or dictionary here that compares its contents. All the lists keep their order and have
an index.

| You need | Use | Why not a type from .NET |
| --- | --- | --- |
| A list inside a method or class | `List<T>` | |
| A fixed list, compared by reference | `ImmutableArray<T>` | |
| A read-only view that follows a list | `ReadOnlyCollection<T>` | |
| A fixed list, set or dictionary that equals another with the same contents, such as a property of a record | `ReadOnlyValueList<T>`, `ReadOnlyValueSet<T>` or `ReadOnlyValueDictionary<TKey, TValue>` | `ImmutableArray<T>`, `ReadOnlyCollection<T>` and the others compare references |
| The same, but you edit it | `ValueList<T>`, `ValueSet<T>` or `ValueDictionary<TKey, TValue>` | `List<T>`, `HashSet<T>` and `Dictionary<TKey, TValue>` compare references |
| To give a data frame its columns | `ListCollection<T>` or `ReadOnlyListCollection<T>` | The constructors in Axiotypic.DataFrames take these types |
| A public list type that callers can read as a span | `ListCollection<T>` or `ReadOnlyListCollection<T>` | `List<T>` needs `CollectionsMarshal`, and `ReadOnlyCollection<T>` has no span |
| A read-only view that follows an `ISet<T>` | `ReadOnlySet<T>` | |
| A read-only view that follows a set with only `IReadOnlySet<T>` | `ReadOnlyWrappedSet<T>` | `ReadOnlySet<T>` takes only an `ISet<T>` |
| A base class that adds members to any `ISet<T>` | `WrappedSet<T>` | .NET has none |
| To compare two dictionaries once | `DictionaryEqualityComparer<TKey, TValue>` | .NET has none |

## Equality

For the value collections in the table, `Equals` compares contents. In C#, `==` does the same when both operands have
the declared collection type. If both operands are declared as `object`, `==` compares references.

A `ValueSet<T>` never equals a `ReadOnlyValueSet<T>`. A subclass compares as its base class does, so an instance of
either can equal one of the other. Two subclasses of `ReadOnlyKeyedValueCollection<TKey, TValue>` can be equal even if
they give the same values different keys.

Use `DictionaryEqualityComparer<TKey, TValue>.Default` to compare dictionaries of different types.

```csharp
var counts = new Dictionary<string, int> { ["a"] = 1 };
var saved = new ReadOnlyValueDictionary<string, int>(counts);
bool same = DictionaryEqualityComparer<string, int>.Default.Equals(counts, saved); // true
```

In F#, cast the first argument to select the overload that takes read-only dictionaries.

```fsharp
open System.Collections.Generic
open Axiotypic.Collections.Generic

let counts = Dictionary<string, int>(dict [ ("a", 1) ])
let saved = ReadOnlyValueDictionary<string, int>(counts)

let same =
    DictionaryEqualityComparer<string, int>.Default.Equals(counts :> IReadOnlyDictionary<_, _>, saved) // true
```

Three rules decide whether contents match:

- **Lookup.** `ContainsKey`, `TryGetValue` and the `Contains` method of a set use the comparer of the collection.
- **Equality.** `Equals`, `==` and `GetHashCode` of a dictionary use the default equality of keys and values. For
  example, `"a"` and `"A"` are distinct even if lookups ignore case. Two sets must have equal comparers, and then their
  items match by that comparer.
- **`SetEquals`.** It uses the comparer of the set that you call it on and ignores the other one. `x.SetEquals(y)` and
  `y.SetEquals(x)` can therefore differ.

Keep the contents of a value collection fixed while you use it as a dictionary key or a set item. Changing its contents
can change its hash code, and lookups then miss it. This also applies to an item inside a read-only collection, and to a
list or set that a subclass passes with `CollectionOwnership.Transfer` and still edits. The `==` of the mutable types
`ValueList<T>`, `ValueSet<T>` and `ValueDictionary<TKey, TValue>` compares contents too. Use `ReferenceEquals` to
ask whether two variables hold the same object.

If collections are nested too deeply for the stack, or one contains itself, comparing, hashing or writing them can
throw `InsufficientExecutionStackException`.

### Compare by another rule

You can derive from every value collection except `ValueList<T>` and `ValueDictionary<TKey, TValue>`, which are
sealed. A subclass can add members, but it cannot override `Equals` or `GetHashCode`. Otherwise `x.Equals(y)` and
`y.Equals(x)` could differ, or equal objects could have different hash codes. Do not implement `IEquatable<T>` again or
declare another `==` in a subclass, because the compiler cannot stop that from causing the same faults.

To compare by another rule, write an `IEqualityComparer<T>` and pass it to the dictionary, set or query that needs it.
This one ignores the case of keys:

```csharp
using Axiotypic.Collections.Generic;

ReadOnlyValueDictionary<string, int> lower = new([new("a", 1)]);
ReadOnlyValueDictionary<string, int> upper = new([new("A", 1)]);
var comparer = new IgnoreKeyCase();
Console.WriteLine(lower == upper);                // False
Console.WriteLine(comparer.Equals(lower, upper)); // True
var seen = new HashSet<ReadOnlyValueDictionary<string, int>>(comparer) { lower };
Console.WriteLine(seen.Contains(upper));          // True

sealed class IgnoreKeyCase : IEqualityComparer<ReadOnlyValueDictionary<string, int>>
{
    public bool Equals(ReadOnlyValueDictionary<string, int>? x, ReadOnlyValueDictionary<string, int>? y)
        => ReferenceEquals(x, y) || (x is not null && y is not null && Entries(x).SequenceEqual(Entries(y)));

    public int GetHashCode(ReadOnlyValueDictionary<string, int> obj)
    {
        var hash = new HashCode();
        foreach (var entry in Entries(obj))
        {
            hash.Add(entry);
        }

        return hash.ToHashCode();
    }

    // Sort the entries, because equal dictionaries can list them in different orders.
    private static IEnumerable<(string Key, int Value)> Entries(ReadOnlyValueDictionary<string, int> source)
        => source.Select(entry => (Key: entry.Key.ToUpperInvariant(), entry.Value))
            .OrderBy(entry => entry.Key, StringComparer.Ordinal)
            .ThenBy(entry => entry.Value);
}
```

```fsharp
open System
open System.Collections.Generic
open Axiotypic.Collections.Generic

// Sort the entries, because equal dictionaries can list them in different orders.
let entries (source: ReadOnlyValueDictionary<string, int>) =
    source
    |> Seq.map (fun entry -> struct (entry.Key.ToUpperInvariant(), entry.Value))
    |> Seq.toArray
    |> Array.sortWith (fun (struct (key1, value1)) (struct (key2, value2)) ->
        match String.CompareOrdinal(key1, key2) with
        | 0 -> compare value1 value2
        | order -> order)

let ignoreKeyCase =
    { new IEqualityComparer<ReadOnlyValueDictionary<string, int>> with
        member _.Equals(x, y) =
            match x, y with
            | NonNull x, NonNull y -> entries x = entries y
            | Null, Null -> true
            | _ -> false

        member _.GetHashCode source =
            let mutable hash = HashCode()

            for entry in entries source do
                hash.Add entry

            hash.ToHashCode() }

let lower = ReadOnlyValueDictionary<string, int>([ KeyValuePair("a", 1) ])
let upper = ReadOnlyValueDictionary<string, int>([ KeyValuePair("A", 1) ])
let same = ignoreKeyCase.Equals(lower, upper) // true
let seen = HashSet([ lower ], ignoreKeyCase)
let found = seen.Contains upper // true
```

### Migrate a subclass that overrides equality

Earlier versions let a subclass override `Equals` and `GetHashCode`. Such a class no longer compiles, and one that was
compiled against an earlier version fails to load.

1. Move the rule to an `IEqualityComparer<T>`, and delete the overrides. A subclass that only repeated the rule of its
   base class needs no comparer.
2. Pass the comparer to each `Dictionary`, `HashSet`, `Distinct` or `GroupBy` that relied on the rule.
3. Replace each comparison and each hash that needs the old rule. The compiler does not find them. They still compile,
   and use the rule of the base class. If a type that holds the collection replaces only one of the two, its equal
   values can have different hashes, and a `HashSet` or `Dictionary` then fails to find them.

| Language | Old code | New code |
| --- | --- | --- |
| C# | `x == y` or `x.Equals(y)` | `comparer.Equals(x, y)` |
| C# | `x != y` | `!comparer.Equals(x, y)` |
| C# | `x.GetHashCode()` | `comparer.GetHashCode(x)` |
| F# | `x = y` or `x.Equals y` | `comparer.Equals(x, y)` |
| F# | `x <> y` | `not (comparer.Equals(x, y))` |
| F# | `hash x` or `x.GetHashCode()` | `comparer.GetHashCode x` |

## Views and copies

`WrappedSet<T>.AsReadOnly()` and `new ReadOnlyKeyedCollection<TKey, TItem>(source)` give live views.
Use the keyed view's `SyncRoot` only for locking. It can be the underlying list, and editing it bypasses the key index.

Use `ListCollection<T>.CreateSnapshot()` or `ValueDictionary<TKey, TValue>.CreateSnapshot()` for a shallow copy.
The existing `AsReadOnly()` methods on these two types do the same thing. Adding, removing or replacing an entry in
the source leaves the snapshot intact. If an item is a reference, both collections still refer to the same object.

`ListCollection<T>.InsertRange` and `AddRange` can read from the list they change. They use pooled storage to
finish queries such as `list.Where(x => x > 0)` before changing the list. Inserting a view can also rent a buffer.
An array or a plain `List<T>` needs no temporary copy.

The constructors and `CreateRange` methods of `ReadOnlyValueList<T>` and `ReadOnlyListCollection<T>` never give the
source access to the new collection's storage. An array, a plain `List<T>` or `HashSet<T>`, or one of this library's
own lists is copied once. Any other source, including a query or a subclass, is copied through a temporary array.
`ReadOnlyListCollection.CreateRange` shares the storage of another `ReadOnlyListCollection<T>` instead.

The argument's declared type selects the constructor. `WrappedSet<T>` wraps an `ISet<T>` and `ReadOnlyWrappedSet<T>`
wraps an `IReadOnlySet<T>`. The `IEnumerable<T>` overloads copy items with the default comparer. The `ISet<T>` overload
copies a `ReadOnlyValueSet<T>` and keeps its comparer.

## Give a keyed collection its keys

A subclass of `ReadOnlyKeyedValueCollection<TKey, TValue>` decides the key of each item. If the key depends on an argument
of your constructor, pass a key selector to the base constructor. The lookups, `Contains` and the JSON converter then all
use that selector.

```csharp
using System.Globalization;
using Axiotypic.Collections.Generic;

var items = new Codes([1], "id-");
int item = items["id-1"]; // 1
bool found = items.Contains(1); // true

sealed class Codes : ReadOnlyKeyedValueCollection<string, int>
{
    private readonly string prefix;

    // Derives every key again, even if the items are another Codes.
    public Codes(IEnumerable<int> items, string prefix) : base(items, item => Key(prefix, item))
        => this.prefix = prefix;

    // Keeps the keys and the selector of the source.
    public Codes(Codes source) : base(source) => prefix = source.prefix;

    protected override string GetKeyForItem(int item) => Key(prefix, item);

    // The key of an item must not change with the current culture.
    private static string Key(string prefix, int item) => prefix + item.ToString(CultureInfo.InvariantCulture);
}
```

```fsharp
open Axiotypic.Collections.Generic

type Codes(items: seq<int>, prefix: string) =
    inherit ReadOnlyKeyedValueCollection<string, int>(items, fun item -> prefix + string item)
    override _.GetKeyForItem item = prefix + string item

let items = Codes([ 1 ], "id-")
let item = items["id-1"] // 1
let found = items.Contains 1 // true
```

The base class calls `GetKeyForItem` only for a collection without a selector. You must still implement it. Give it the
same rule. The constructor that takes only a sequence, `base(items)`, calls it before the body of your constructor runs.
A field that the body sets is then still null or zero, so the lookups and `Contains` can use different keys.

JSON holds only the items. The converter creates the collection with its parameterless constructor and uses the selector
that this constructor passes. If `Codes()` passes the prefix `"json-"`, a collection written with `"id-"` comes back with
keys such as `"json-1"`.

A collection and its copies keep everything that the selector refers to in memory. To use a value from another
collection, such as `source.prefix`, copy the value to a parameter first, so that the selector does not hold the source.

To correct a subclass that has this fault, add the selector to its call of the base constructor. Code that creates the
collection needs no change. A class that derives from your subclass and overrides `GetKeyForItem` does. Its override no
longer sets the keys, so add a constructor to your subclass that takes a selector, and pass one from the derived class.
Keep `base(source)` in a copy constructor that takes over the keys of a source of the same type.

## Give a subclass a list or set that you already have

A class that derives from `ReadOnlyValueList<T>`, `ReadOnlyValueSet<T>` or `ValueSet<T>` can pass its own
`List<T>` or `HashSet<T>` to the base constructor. A `CollectionOwnership` value says what happens to it:

- **`Copy`** copies the items. You can go on using the original. A copied set keeps its comparer.
- **`Transfer`** stores the items in that list or set, without a copy. Do not use the original again. A later change to
  it would also change the collection, and its hash code.

```csharp
using Axiotypic.Collections.Generic;

// The set is new and nothing else refers to it, so the collection can take it over.
sealed class Names(IEnumerable<string> names)
    : ReadOnlyValueSet<string>(new HashSet<string>(names, StringComparer.OrdinalIgnoreCase), CollectionOwnership.Transfer);

// The caller keeps the list, so the collection copies it.
sealed class Scores(List<int> scores) : ReadOnlyValueList<int>(scores, CollectionOwnership.Copy);
```

```fsharp
open System
open System.Collections.Generic
open Axiotypic.Collections.Generic

// The set is new and nothing else refers to it, so the collection can take it over.
type Names(names: seq<string>) =
    inherit ReadOnlyValueSet<string>(HashSet<string>(names, StringComparer.OrdinalIgnoreCase), CollectionOwnership.Transfer)

// The caller keeps the list, so the collection copies it.
type Scores(scores: List<int>) =
    inherit ReadOnlyValueList<int>(scores, CollectionOwnership.Copy)
```

A class that derives from `ListCollection<T>` and passes a `List<T>` always shares it. A change to either shows in both.
To copy the items instead, cast the list to `IEnumerable<T>`.

### Update constructor calls from 0.27.0

| Call in 0.27.0 | Call now |
| --- | --- |
| `new ListCollection<int>(count: 10)` | `new ListCollection<int>(capacity: 10)` |
| `: ReadOnlyValueCollection<int>(items, noCopy: true)` | `: ReadOnlyValueList<int>(items, CollectionOwnership.Transfer)` |
| `: ReadOnlyValueSet<int>(set, noCopy: true)` | `: ReadOnlyValueSet<int>(set, CollectionOwnership.Transfer)` |
| `: ValueSet<int>(set, noCopy: true)` | `: ValueSet<int>(set, CollectionOwnership.Transfer)` |
| `: base(isReadOnly)` in a class that derives from `ReadOnlyKeyedValueCollection<TKey, TValue>` | `: base()` |

In F#, make the same changes:

| Call in 0.27.0 | Call now |
| --- | --- |
| `ListCollection<int>(count = 10)` | `ListCollection<int>(capacity = 10)` |
| `inherit ReadOnlyValueCollection<int>(items, noCopy = true)` | `inherit ReadOnlyValueList<int>(items, CollectionOwnership.Transfer)` |
| `inherit ReadOnlyValueSet<int>(set, noCopy = true)` | `inherit ReadOnlyValueSet<int>(set, CollectionOwnership.Transfer)` |
| `inherit ValueSet<int>(set, noCopy = true)` | `inherit ValueSet<int>(set, CollectionOwnership.Transfer)` |
| `inherit ReadOnlyKeyedValueCollection<string, int>(true)` | `inherit ReadOnlyKeyedValueCollection<string, int>()` |

- **Capacity.** The constructor still creates an empty list. A negative capacity now names `capacity` in
  `ArgumentOutOfRangeException.ParamName`.
- **Ownership.** `noCopy` accepted only `true`. Use `CollectionOwnership.Copy` if your class does not own the list or set.
- **Keyed collections.** Both values of `isReadOnly` created the same read-only collection.
- **Rebuild.** Rebuild each subclass that called a constructor with `noCopy` or `isReadOnly`. A compiled call to one of
  them throws `MissingMethodException`.

## Migrate writes to a mutable collection

Move `Add`, `Clear`, `TryAdd` and indexer assignments to a mutable collection before publishing the result. This also
applies to custom deserializers. These writes now throw `NotSupportedException` on a read-only value collection.
Previously, they could change its hash while it was a dictionary key.

```csharp
// Old code wrote to the published dictionary.
var old = new ValueDictionary<string, int>().AsReadOnly();
old.TryAdd("a", 1);

// Fill the mutable dictionary first. Use a fresh copy for later edits.
var counts = new ValueDictionary<string, int> { ["a"] = 1 };
var first = counts.CreateSnapshot();
var edits = new ValueDictionary<string, int>(first) { ["a"] = 2 };
var second = edits.CreateSnapshot(); // first["a"] is still 1

ListCollection<int> numbers = [1, 2];
var saved = numbers.CreateSnapshot();
```

```fsharp
open System.Collections.Generic
open Axiotypic.Collections.Generic

// Old code wrote to the published dictionary.
let old = ValueDictionary<string, int>().AsReadOnly()
old.TryAdd("a", 1) |> ignore

// Fill the mutable dictionary first. Use a fresh copy for later edits.
let counts = ValueDictionary<string, int>()
counts["a"] <- 1
let first = counts.CreateSnapshot()
let edits = ValueDictionary<string, int>(source = first)
edits["a"] <- 2
let second = edits.CreateSnapshot() // first["a"] is still 1

let numbers = ListCollection<int>([ 1; 2 ])
let saved = numbers.CreateSnapshot()
```

For a live set view, keep the original `WrappedSet<T>` and edit it. For a fixed set of items, pass the completed
sequence to the `ReadOnlyValueSet<T>` constructor. Likewise, pass a completed sequence to a read-only value list, sorted
dictionary or keyed collection.

### Use the new names of lists and sets

| Old name | New name |
| --- | --- |
| `ValueCollection<T>` | `ValueList<T>` |
| `ReadOnlyValueCollection<T>` and `ReadOnlyValueCollection` | `ReadOnlyValueList<T>` and `ReadOnlyValueList` |
| `JsonReadOnlyValueCollectionConverter<T>` | `JsonReadOnlyValueListConverter<T>` |
| `Set<T>` and `Set` | `WrappedSet<T>` and `WrappedSet` |

The members, equality and JSON are the same, so JSON that you have saved still reads.

- **Names that stay.** `ReadOnlyKeyedValueCollection<TKey, TValue>`, `JsonKeyedValueCollectionConverter` and
  `WithValueCollections()` keep theirs. So does `ValueCollection<TValue, T>` in Axiotypic.Values, which is another type.
- **Generated JSON contexts.** The names of generated properties change too. For example,
  `AppJsonContext.Default.ReadOnlyValueCollectionInt32` is now `AppJsonContext.Default.ReadOnlyValueListInt32`.
- **F# sets.** `Set<int>` is now F#'s own type again after `open Axiotypic.Collections.Generic`. If you meant the type
  from this package, write `WrappedSet<int>`.
- **Compiled programs.** A program built against an earlier version throws `TypeLoadException` when it uses an old name.
  Rebuild it.

### Replace casts to a read-only value collection

You can no longer cast an array, `HashSet<T>`, `Dictionary<TKey, TValue>` or other collection to a read-only value
collection. Call a constructor, which copies the items as the cast did. It takes any sequence, including a `List<T>`.

| Old cast | C# | F# |
| --- | --- | --- |
| `(ReadOnlyValueCollection<int>)items` | `new ReadOnlyValueList<int>(items)` or `[.. items]` | `ReadOnlyValueList<int>(items)` |
| `(ReadOnlyValueSet<int>)items` | `new ReadOnlyValueSet<int>(items)` or `[.. items]` | `ReadOnlyValueSet<int>(items)` |
| `(ReadOnlyValueDictionary<string, int>)map` | `new ReadOnlyValueDictionary<string, int>(map)` | `ReadOnlyValueDictionary<string, int>(map)` |
| `(ReadOnlySortedValueDictionary<string, int>)map` | `new ReadOnlySortedValueDictionary<string, int>(map)` | `ReadOnlySortedValueDictionary<string, int>(map)` |

In F#, the old call was `ReadOnlyValueCollection<int>.op_Explicit items`.

- **Comparers.** The casts never kept the comparer of a `HashSet<T>` or a `Dictionary<TKey, TValue>`, and the
  constructors do not either. For a dictionary, pass it: `new ReadOnlyValueDictionary<string, int>(map, map.Comparer)`.
- **Empty sources.** For a list or a set, a cast of an empty source returned the shared `Empty`. `[.. items]` does too,
  but a constructor creates a new instance. The two are equal.
- **Null sources.** The constructors also throw `ArgumentNullException`, but `ParamName` can differ.
- **Subclasses of `HashSet<T>`.** If yours enumerates different items from those it stores, the cast copied what it
  enumerates. The set constructor does too, but the list constructor and `[.. items]` can copy the stored items. For
  both lists and sets, `[.. items.Select(item => item)]` copies what it enumerates. In F#, pass `Seq.map id items` to
  the list constructor.
- **Casts that still compile.** The compiler cannot check a cast from `dynamic`, or one that an expression tree makes
  with `Expression.Convert`. Your code still builds, and then the first throws `RuntimeBinderException` and the second
  throws `InvalidOperationException`. Search for these casts. For a `dynamic` value that holds strings, write
  `new ReadOnlyValueSet<string>((IEnumerable<string>)items)`.
- **Casts to keep.** A cast from `object` or an interface only checks the type. It still works.
- **Compiled programs.** A program built against an earlier version throws `MissingMethodException` at such a cast.
  Rebuild it.

### Replace `Empty` on a mutable collection

`ListCollection<T>`, `ValueCollection<T>` (now `ValueList<T>`), `ValueSet<T>` and `ValueDictionary<TKey, TValue>` no
longer have an `Empty` field. Their type said that you could edit the shared instance, but every edit threw
`NotSupportedException`. Choose the replacement by what happens to the collection next.

| Removed | To edit it | To share it as fixed, empty data |
| --- | --- | --- |
| `ListCollection<T>.Empty` | `new ListCollection<T>()` | `ReadOnlyListCollection<T>.Empty` |
| `ValueCollection<T>.Empty` | `new ValueList<T>()` | `ReadOnlyValueList<T>.Empty` |
| `ValueSet<T>.Empty` | `new ValueSet<T>()` | `ReadOnlyValueSet<T>.Empty` |
| `ValueDictionary<TKey, TValue>.Empty` | `new ValueDictionary<TKey, TValue>()` | `ReadOnlyValueDictionary<TKey, TValue>.Empty` |

```csharp
// To edit: each line creates a new collection. For these declared types, [] does the same as new().
ListCollection<int> list = [];
ValueList<int> values = [];
ValueSet<int> set = [];
ValueDictionary<string, int> counts = [];
list.Add(1);

// To share: each line returns the one instance of its type, which rejects every change.
var noList = ReadOnlyListCollection<int>.Empty;
var noValues = ReadOnlyValueList<int>.Empty;
var noSet = ReadOnlyValueSet<int>.Empty;
var noCounts = ReadOnlyValueDictionary<string, int>.Empty;
```

If the variable, parameter or property has an interface type, call the constructor. For `ICollection<T>` and `IList<T>`,
`[]` creates a `List<T>`, which keeps duplicates and does not compare its contents.

```csharp
ICollection<int> ids = new ValueSet<int>(); // still a set
ICollection<int> plain = [];                // a List<int>, which keeps duplicates
```

F# has no collection expressions for these types, so call the constructor.

```fsharp
open Axiotypic.Collections.Generic

let list = ListCollection<int>()
let values = ValueList<int>()
let set = ValueSet<int>()
let counts = ValueDictionary<string, int>()
list.Add 1

let noList = ReadOnlyListCollection<int>.Empty
let noValues = ReadOnlyValueList<int>.Empty
let noSet = ReadOnlyValueSet<int>.Empty
let noCounts = ReadOnlyValueDictionary<string, int>.Empty
```

- **Equality.** A read-only collection never equals a mutable one, even if both are empty. If you change one side of a
  comparison to a read-only type, change the other side too. For dictionaries, you can use
  `DictionaryEqualityComparer<TKey, TValue>.Default` instead.
- **Identity.** If code compares a reference with `Empty` to find out whether there are items, test `Count == 0`.
- **JSON.** System.Text.Json can read a `ListCollection<T>` but not a `ReadOnlyListCollection<T>`. If a property is read
  from JSON, use `ReadOnlyValueList<T>`, which compares its contents, or keep `ListCollection<T>` and call its
  constructor. The other read-only types in the table can be read.
- **Compiled programs.** A program built against an earlier version throws `MissingFieldException` when it reads one of
  these fields. Rebuild it.
- **`IsReadOnly`.** It is now always `false` on these four types. `ValueSet<T>` has it as a public property, as the
  others do.
- **Subclasses of `ValueSet<T>`.** If your subclass declares its own `IsReadOnly`, the compiler warns that it hides the
  inherited property (CS0108). Delete yours if it only forwards to `ICollection<T>.IsReadOnly`. This applies even if you
  never used `Empty`.

### Read existing JSON for a keyed collection

If your class derives from `ReadOnlyKeyedValueCollection<TKey, TValue>` and relies on System.Text.Json to add
items, register a converter for the concrete type before upgrading. Keep the public parameterless constructor.
The converter reads the same JSON arrays and uses your key selector. For example, given a `Products` collection of
`Product` items with string keys, pass these options to `JsonSerializer.Deserialize`.

```csharp
var options = new JsonSerializerOptions();
options.Converters.Add(new JsonKeyedValueCollectionConverter<Products, string, Product>());
```

```fsharp
let options = System.Text.Json.JsonSerializerOptions()
options.Converters.Add(JsonKeyedValueCollectionConverter<Products, string, Product>())
```

Alternatively, put `[JsonConverter(typeof(JsonKeyedValueCollectionConverter<Products, string, Product>))]` on the
concrete class in C#. A custom converter that already builds the collection from a sequence needs no change.

### Catch `JsonException` for a repeated key in JSON

If two items in the JSON array of a keyed collection have the same key, `JsonKeyedValueCollectionConverter` now throws
`JsonException`. It used to throw `ArgumentException`. If you catch that for a repeated key, catch `JsonException`
instead. It also covers JSON that is malformed in other ways.

```csharp
try
{
    return JsonSerializer.Deserialize<Products>(json, options);
}
catch (JsonException error) // was ArgumentException
{
    // $: The item at index 1 has the same key as an earlier item.
    Console.Error.WriteLine($"{error.Path}: {error.Message}");
    return null;
}
```

```fsharp
try
    JsonSerializer.Deserialize<Products>(json, options) |> Option.ofObj
with :? JsonException as error -> // was ArgumentException
    // $: The item at index 1 has the same key as an earlier item.
    eprintfn $"{error.Path}: {error.Message}"
    None
```

- **Where the item is.** The message gives the index of the later item, counted from 0, and not its key. `Path` leads to
  the collection and can end with the same index. The line and byte position do not point to the item.
- **A collection inside another.** `Path` starts at the nearest enclosing collection that is read by its own converter,
  as in `$[1].Tags`. The read-only value collections and other keyed collections have one. Mutable collections, such as
  `ValueList<T>`, and arrays do not. For the path from the root of the document, such as `$.Lines[1].Tags[1]`,
  call [`WithValueCollections()`](#describe-the-contents-to-systemtextjson).
- **What stays the same.** A constructor that copies a sequence still throws `ArgumentException` for a repeated key. The
  converter passes exceptions from your key selector through. System.Text.Json can wrap its own errors in
  `JsonException`, for example when the selector calls `JsonElement.GetGuid()` on a value of the wrong kind or format.

## Read-only types and `Empty`

Read-only value collections report `IsReadOnly` through `ICollection<T>`. Attempts to change them through that
interface, `IList`, `ISet<T>` or `IDictionary<TKey, TValue>` throw `NotSupportedException`. The dictionary extension
`TryAdd` returns `false` for an existing key and throws for a new one.

System.Text.Json reads value lists and sets from arrays and both kinds of value dictionary from objects. The converters
build the collection before returning it. For a keyed collection, register the converter described above or supply your
own. If you use a generated `JsonSerializerContext`, include a `[JsonSerializable]` entry for each custom key, value or
item type. A converter on a collection hides those types from the source generator. If a collection holds a nullable
custom type such as `Grade?`, name that type in the entry: `[JsonSerializable(typeof(Grade?))]`.

These types, and the nullable form of each value type, need no entry:

- **Integers:** `byte`, `sbyte`, `short`, `ushort`, `int`, `uint`, `long`, `ulong`, `Int128` and `UInt128`.
- **Other numbers:** `Half`, `BFloat16`, `float`, `double`, `decimal`, `Decimal32`, `Decimal64` and `Decimal128`.
- **Dates and times:** `DateTime`, `DateTimeOffset`, `DateOnly`, `TimeOnly` and `TimeSpan`.
- **Others:** `string`, `char`, `bool`, `Guid`, `Uri`, `Version`, `byte[]` and `JsonElement`.

If a collection holds `object`, add an entry for `object` to read it, and one for the type of each value to write it. The
value types above need no entry for writing if you call
[`WithValueCollections()`](#describe-the-contents-to-systemtextjson). By default, non-null values read as `object` become
`JsonElement`. The analyzer below does not report these entries.

If an entry is missing, reading and writing throw `NotSupportedException`. The package has an analyzer that finds this
when you build a C# project:

| Diagnostic | Meaning |
| --- | --- |
| `AXCA0001` | A JSON context includes a value collection but not a type that it holds. Add the entry that the message names. |

- **Projects it checks.** Every C# project that uses this package, directly or through another package.
- **Converters it sees.** It reads the `[JsonConverter]` attribute on a collection type. It cannot see a converter on a
  property or in the options, so it can miss a missing entry or warn about a collection that your own converter handles.
- **Warnings you can suppress.** Another context in the same options can supply the type for reading, but the context's
  own generated writer still throws. A record parameter with `[property: JsonIgnore]` works without an entry, but also
  gives the warning. An entry is safe in both cases.

By default, a JSON schema or an OpenAPI document does not say what these collections hold.
[Describe the contents](#describe-the-contents-to-systemtextjson) to correct that.

With the default System.Text.Json options, a dictionary keeps the last value for a repeated name in a JSON object. Set
`AllowDuplicateProperties` to `false` to reject it. That option does not apply to a keyed collection, which is an array.
Its converter always throws `JsonException` for a repeated key. Constructors that copy entries throw `ArgumentException`.

JSON does not say how a dictionary or set compared its keys or items, so reading uses the default comparer. To use
another, [choose it in the options](#choose-the-comparer-when-you-read-json).

System.Text.Json cannot deserialize `ReadOnlyListCollection<T>`, `ReadOnlyWrappedSet<T>` or
`ReadOnlyKeyedCollection<TKey, TItem>`.

Only read-only types have an `Empty` field. It holds a shared instance that rejects every change. For a read-only list
or set with an `Empty` field, `[]` returns that instance. For dictionaries and mutable types, `[]` and `new()` both
create a new instance. An empty read-only collection rejects writes regardless of how you created it.
To replace `Empty` on a mutable type, see [the migration](#replace-empty-on-a-mutable-collection).

### Describe the contents to System.Text.Json

System.Text.Json treats a type with a converter as a single value. A schema then leaves out the items, and
`JsonException.Path` starts at the collection, as in `$[1].Id`. To correct both, call `WithValueCollections()` on the
resolver in your options. The path is then `$.Lines[1].Id`.

```csharp
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Axiotypic.Collections.Generic;

var options = new JsonSerializerOptions
{
    TypeInfoResolver = new DefaultJsonTypeInfoResolver().WithValueCollections(),
};
```

```fsharp
open System.Text.Json
open System.Text.Json.Serialization.Metadata
open Axiotypic.Collections.Generic

let options =
    JsonSerializerOptions(TypeInfoResolver = DefaultJsonTypeInfoResolver().WithValueCollections())
```

For a generated context, use `AppJsonContext.Default.WithValueCollections()` and pass the options to the serializer. The
context's own properties, such as `AppJsonContext.Default.Order`, do not use the resolver.

ASP.NET Core uses the same options for its JSON and its OpenAPI documents. Add your own contexts first, because a context
that you insert later comes before this resolver.

```csharp
builder.Services.ConfigureHttpJsonOptions(options =>
    options.SerializerOptions.TypeInfoResolver = options.SerializerOptions.TypeInfoResolver?.WithValueCollections());
```

- **What it covers.** The read-only value lists, sets and dictionaries, and each keyed collection that uses
  `JsonKeyedValueCollectionConverter`.
- **Numbers.** `[JsonNumberHandling]` on a property, or on the type that declares it, applies to the numbers in the
  collection, as it does for an array. Without this resolver, the attribute on a property throws and the attribute on a
  type has no effect on the collection. If a type has the attribute, its JSON can change.
- **References.** With `ReferenceHandler.Preserve`, an item that also appears elsewhere is written as a reference. JSON
  written without this resolver can fail to read with it, and the reverse. Change every program that exchanges such JSON
  at the same time. To keep stored JSON, read it with your old options and write it again with the new ones.
- **Repeated names.** When it reads a `ReadOnlySortedValueDictionary<string, TValue>`, or a
  `ReadOnlyValueDictionary<string, TValue>` with a comparer that you chose, it holds every value until the object ends,
  including values that a repeated name replaces. Limit the size of JSON from outside your program, or set
  `AllowDuplicateProperties` to `false` to stop at an exact repeat.
- **Custom keys that sort as equal.** If a custom key type sorts two keys as equal but its `Equals` tells them apart, a
  sorted dictionary can keep an earlier value for them. For example, `{"a":1,"A":2,"a":3}` can keep 2 for a key that sorts
  without regard to case. The same applies to string keys that you read with a `JsonConverter<object>`. Without this
  resolver, or with a converter that has a comparer, the last value wins. Make `CompareTo` and `Equals` agree,
  [choose a comparer](#choose-the-comparer-when-you-read-json), or leave out the resolver.
- **Long collections.** `SerializeAsync` can write a collection in parts.
- **Trimming and Native AOT.** It uses no reflection of its own. A generated context still needs an entry for each custom
  key or item type.

### Choose the comparer when you read JSON

A JSON object or array holds the entries or items, but not the comparer of the dictionary or set that wrote it. The
copy that you read back uses the default comparer. A dictionary that ignored case no longer does. The default order of
strings follows the culture and can treat two spellings as one key, so a sorted dictionary can lose entries.

To choose the comparer, create the converter with it and add the converter to your options:

```csharp
using System.Text.Json;
using Axiotypic.Collections.Generic;

var options = new JsonSerializerOptions();
options.Converters.Add(new JsonReadOnlySortedValueDictionaryConverter<string, int>(StringComparer.Ordinal));
options.Converters.Add(new JsonReadOnlyValueDictionaryConverter<string, int>(StringComparer.OrdinalIgnoreCase));
options.Converters.Add(new JsonReadOnlyValueSetConverter<string>(StringComparer.OrdinalIgnoreCase));

// An accented e as one character, and as a letter with a combining accent. Many cultures sort them as equal.
const string Json = """{"\u00e9":1,"e\u0301":2}""";
var ids = JsonSerializer.Deserialize<ReadOnlySortedValueDictionary<string, int>>(Json, options)!;
Console.WriteLine(ids.Count); // 2

var codes = JsonSerializer.Deserialize<ReadOnlyValueDictionary<string, int>>("""{"a":1}""", options)!;
Console.WriteLine(codes.ContainsKey("A")); // True
```

```fsharp
open System
open System.Text.Json
open Axiotypic.Collections.Generic

let options = JsonSerializerOptions()
options.Converters.Add(JsonReadOnlySortedValueDictionaryConverter<string, int>(StringComparer.Ordinal))
options.Converters.Add(JsonReadOnlyValueDictionaryConverter<string, int>(StringComparer.OrdinalIgnoreCase))
options.Converters.Add(JsonReadOnlyValueSetConverter<string>(StringComparer.OrdinalIgnoreCase))

// An accented e as one character, and as a letter with a combining accent. Many cultures sort them as equal.
let json = """{"\u00e9":1,"e\u0301":2}"""
let ids = nonNull (JsonSerializer.Deserialize<ReadOnlySortedValueDictionary<string, int>>(json, options))
printfn $"{ids.Count}" // 2

let codes = nonNull (JsonSerializer.Deserialize<ReadOnlyValueDictionary<string, int>>("""{"a":1}""", options))
printfn $"""{codes.ContainsKey "A"}""" // True
```

- **What it covers.** Each converter serves one collection type, such as `ReadOnlyValueDictionary<string, int>`, wherever
  it appears in the JSON. Add one for each type that needs a comparer. A null comparer means the default.
- **Contexts and resolvers.** It works with reflection and with a generated context, with or without
  `WithValueCollections()`. Pass the options to the serializer. The context's own properties do not use them.
- **One property.** To treat one property differently, set `JsonPropertyInfo.CustomConverter` in a modifier of the
  resolver. `WithValueCollections()` does not describe the contents of that property.
- **Keys that compare as equal.** A dictionary keeps the first spelling and the last value. If you set
  `AllowDuplicateProperties` to `false`, reading throws `JsonException`.
- **Items that compare as equal.** A set keeps the first. `AllowDuplicateProperties` does not apply to an array.
- **Keys that are not strings.** With a comparer other than the default, `WithValueCollections()`
  [leaves such a dictionary to its converter](#use-a-comparer-for-keys-that-are-not-strings).
- **Saved data.** The JSON is the same with or without a comparer, so you can read what you saved before. The exception
  is a dictionary whose keys are not strings, if you use both `WithValueCollections()` and `ReferenceHandler.Preserve`.
  If a program read a file with the default comparer and saved it again, entries that it merged are no longer in the
  file.
- **Types that you can edit.** `ValueDictionary<TKey, TValue>` and `ValueSet<T>` are always read with the default comparer.

#### Use a comparer for keys that are not strings

System.Text.Json merges the keys of a read-only dictionary by their own equality before this library sees them.
`WithValueCollections()` can prevent that only for strings. For other keys, such as `int`, a converter with a comparer
reads and writes the dictionary itself. So does one for string keys that you read with a `JsonConverter<object>`. The
entries are right, but the dictionary then behaves as it does without the resolver:

- **Schemas and errors.** A schema does not describe the contents, and an error path starts at the dictionary.
- **Numbers.** `[JsonNumberHandling]` on a property that holds the dictionary throws `InvalidOperationException`. On the
  type that declares the property, it has no effect on the dictionary. `JsonSerializerOptions.NumberHandling` applies.
- **References.** With `ReferenceHandler.Preserve`, objects inside the dictionary and outside it do not share
  references. JSON that you saved before you added the comparer can fail to read.

If the comparer only changes the order of the keys, and no two keys compare as equal, add no converter. Read the
dictionary with the default comparer and copy it:

```csharp
var descending = Comparer<int>.Create((x, y) => y.CompareTo(x));
var read = new ReadOnlySortedValueDictionary<int, string>(new Dictionary<int, string> { [1] = "a", [2] = "b" });
var sorted = new ReadOnlySortedValueDictionary<int, string>(read, descending); // 2, 1
```

```fsharp
let descending = Comparer<int>.Create(fun x y -> compare y x)
let read = ReadOnlySortedValueDictionary<int, string>(dict [ (1, "a"); (2, "b") ])
let sorted = ReadOnlySortedValueDictionary<int, string>(read :> seq<_>, descending) // 2, 1
```

## Sorted dictionaries

The default string order follows the current culture. If the culture changes, lookups can miss existing keys.
Copying a `ReadOnlySortedValueDictionary<TKey, TValue>` keeps its comparer. For the default string comparer, the
copy skips checking the keys when the source recorded the same sort order. A plain `SortedDictionary<string, TValue>`
does not record which culture it used, so the copy checks the order before reusing the tree.
Pass `StringComparer.Ordinal` for the same order and lookups across cultures. To keep that order when you read JSON,
[pass it to the converter](#choose-the-comparer-when-you-read-json) too.

## Display

`CollectionWriter.WriteToString` writes a collection as text to read. Use a serializer to exchange data.

By default, it uses the current culture, writes null in the same way as an empty string, and leaves quotes and control
characters unescaped. For a notebook, set options that show what is missing and what was left out:

```csharp
using System.Globalization;
using Axiotypic.Collections.Generic;

var display = new CollectionOutputOptions
{
    FormatProvider = CultureInfo.InvariantCulture,
    NullText = "null",
    EscapeText = true,
    RecognizeAllNumericTypes = true,
    MaximumCount = 3,
    ShowTruncation = true,
};

double?[] scores = [1.5, null, 2, 4, 5];
string?[] notes = [null, "", "say \"hi\""];
Console.WriteLine(CollectionWriter.WriteToString(scores, display)); // [1.5,null,2,... (2 more)]
Console.WriteLine(CollectionWriter.WriteToString(notes, display));  // [null,"","say \"hi\""]
```

```fsharp
open System
open System.Globalization
open Axiotypic.Collections.Generic

let display =
    CollectionOutputOptions(
        FormatProvider = CultureInfo.InvariantCulture,
        NullText = "null",
        EscapeText = true,
        RecognizeAllNumericTypes = true,
        MaximumCount = 3,
        ShowTruncation = true
    )

let scores = [| Nullable 1.5; Nullable(); Nullable 2.0; Nullable 4.0; Nullable 5.0 |]
printfn "%s" (CollectionWriter.WriteToString(scores, display)) // [1.5,null,2,... (2 more)]
```

- **Limits.** `MaximumCount` limits the number of items. Each item can still be any length. The writer never reads an
  item past the limit. It gives the number left for an array, a collection type from `System.Collections.Generic`, or a
  list, value set or value dictionary from this library. For anything else, such as a LINQ query or a derived class, the
  marker is `... (limit reached)`, and there may be no more items.
- **Numbers.** By default, only the primitive number types and `decimal` go without quotes. `RecognizeAllNumericTypes`
  adds nullable numbers and the other .NET number types, such as `Half`, `Int128` and `Decimal64`. Numbers in a
  collection of `object` keep their quotes. Set `NullText` too, or a missing number writes nothing.
- **Decimal commas.** A comma always separates the items. In a culture with a decimal comma, 1.5 and 2.5 become
  `[1,5,2,5]`. Set `FormatProvider` to the invariant culture to avoid this.
- **Nested collections.** The options do not apply inside an item that is itself a collection. Write each inner
  collection with the options first. Then write the results with new options, in which you set only
  `QuoteNonNumericValues` to `false`. If you reuse the first options, `EscapeText` escapes the inner text twice.
- **Untrusted text.** Set `EscapeText` to `true`, or escape the text yourself, before you display it in a terminal or
  log. `EscapeText` leaves `NullText` and the numeric types as they are.

## Array builder

The experimental `Axiotypic.Collections.Memory.ArrayBuilder<T>` can grow from a caller's span into pooled storage.
Suppress `AXIOTYPIC001` to use it. F# reports warning 57 instead. Dispose the builder once.

To let another method change the builder, pass it with `ref`. C# does not allow that for a `using` variable, so declare
an ordinary variable and call `Dispose` in a `finally` block. A method that only reads the builder can take it with
`in`. Do not call `Add`, `AddRange`, `DrainToMemory` or `Dispose` through an `in` or `ref readonly` parameter. C# runs
them on a copy, and two copies can return the same rented array to the pool.

```csharp
#pragma warning disable AXIOTYPIC001 // The builder stays in this method.
using var builder = new ArrayBuilder<int>(stackalloc int[64], rentFromPool: true);
#pragma warning restore AXIOTYPIC001
builder.Add(1);
builder.AddRange([2, 3]);
Memory<int> items = builder.DrainToMemory(); // Valid after the builder is disposed
```

```fsharp
#nowarn "57"

open Axiotypic.Collections.Memory

let build () =
    // A mutable binding stops F# from copying the builder before each call.
    let mutable builder = new ArrayBuilder<int>(64, rentFromPool = true)

    try
        builder.Add 1
        builder.AddRange [| 2; 3 |]
        builder.DrainToMemory() // Valid after the builder is disposed
    finally
        builder.Dispose()
```

Each way to read the items has one rule, whatever storage the builder uses:

| Member | What you get | How long it lasts |
| --- | --- | --- |
| `WrittenSpan` | A view of the builder's storage | Until the builder next grows, drains or is disposed |
| `ToArray()` | A new copy, which converts to `Memory<T>` or `ReadOnlyMemory<T>` | As long as you keep it |
| `DrainToMemory()` | The items themselves. The builder is left empty. | As long as you keep it |

`DrainToMemory()` passes on an array that the builder allocated without copying it. It has to copy a rented array or a
caller's span. No member returns memory over a rented array. Call it on the builder's own variable or on a `ref`
parameter. Through an `in` or `ref readonly` parameter, use `ToArray()`.

`AddRange` takes an array, a span or any other sequence. A span can be part of the builder's own storage, as in
`builder.AddRange(builder.WrittenSpan)`. A null array or sequence throws `ArgumentNullException`. C# converts a null
string to an empty span, so for an `ArrayBuilder<char>` it adds nothing.

The builder clears pooled arrays that contain references. It does not erase bytes or other values without references.

### Update code written for 0.27.0

| 0.27.0 | Now |
| --- | --- |
| `Buffer` | `WrittenSpan` |
| `BufferAllocated` | Removed. For a builder that started in your span, use `builder.Count > 0 && !builder.WrittenSpan.Overlaps(span)`. It is true once the items have moved to an array. |
| `ToMemory()` or `ToReadOnlyMemory()` on the last use of a local builder or a `ref` parameter | `DrainToMemory()`, which avoids a copy |
| `ToMemory()` or `ToReadOnlyMemory()` anywhere else, including an `in` or `ref readonly` parameter | `ToArray()`, which copies. Do not use `DrainToMemory()` there. |
| `ToMemory()` to edit the builder's items | No replacement. Edit your own copy from `ToArray()`. |
| C#: `AddRange` with a sequence that also converts to an array, such as `StringValues` | C# now converts it. An empty `StringValues` becomes a null array, which throws. To add nothing instead, use `AddRange((IEnumerable<string?>)values)`. |
| F#: `AddRange` with a literal whose items need a conversion, such as `[ 1; "a" ]` for an `ArrayBuilder<obj>` | Give the literal a type, as in `AddRange([ 1; "a" ]: obj list)`. Without one it no longer compiles. |
| The static class `ArrayBuilder` | Removed. It had no public members. |
