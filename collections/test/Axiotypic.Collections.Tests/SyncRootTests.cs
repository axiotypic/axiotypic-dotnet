// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections;

namespace Axiotypic.Collections.Generic;

public class SyncRootTests
{
    [Fact]
    public void ListCollectionUsesOneLockForThePropertyAndTheInterface()
    {
        var list = new ListCollection<int>();
        lock (list.SyncRoot)
        {
            Assert.True(Monitor.IsEntered(((ICollection)list).SyncRoot));
        }
    }

    [Fact]
    public void ValueDictionaryLockExcludesCallersThatHoldItAsAnObject()
    {
        var dictionary = new ValueDictionary<string, int>();
        lock (dictionary.SyncRoot)
        {
            object root = dictionary.SyncRoot;
            Assert.True(Monitor.IsEntered(root));
        }
    }
}
