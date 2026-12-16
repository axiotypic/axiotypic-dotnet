# Axiotypic.Collections

`ValueCollection<T>`, `ValueSet<T>` and `ValueDictionary<TKey, TValue>` compare their contents.
Set equality also checks the element comparers. Keep the contents stable while using a collection
as a dictionary key.

```csharp
using Axiotypic.Collections.Generic;

ValueSet<int> left = [1, 2, 2];
ValueSet<int> right = [2, 1];
Console.WriteLine(left.Equals(right)); // True

var items = new Set<int>();
var view = items.AsReadOnly();
items.Add(42);
Console.WriteLine(view.Contains(42)); // True
```

`Set<T>.AsReadOnly()` gives a live view. Use `ToArray()` for a separate snapshot.

The experimental `Axiotypic.Collections.Memory.ArrayBuilder<T>` can grow from a caller's span
into pooled storage. Pass the builder by reference and dispose it once. Its `Buffer` contains
only written elements and stays valid until the next resize or disposal.
