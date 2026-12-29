// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian.Benchmarks;

internal readonly record struct UnitState(int Unit, ulong Seed, RefitStatus Status = RefitStatus.NotStarted)
{
    internal bool Finished => Status is RefitStatus.Succeeded or RefitStatus.CheckFailed
        or RefitStatus.Failed or RefitStatus.Canceled;
}

// Publish is the existing synchronous callback. Only the application reader runs outside the callback lock.
internal sealed class Latest(UnitState[] schedule)
{
    private readonly Dictionary<int, int> _index =
        Enumerable.Range(0, schedule.Length).ToDictionary(i => schedule[i].Unit);
    private readonly RefitProgress?[] _slots = new RefitProgress?[schedule.Length];

    internal int Publications { get; private set; }

    internal void Publish(RefitProgress item)
    {
        Volatile.Write(ref _slots[_index[item.Unit]], item);
        Publications++;
    }

    internal UnitState[] Read()
    {
        var states = new UnitState[_slots.Length];
        for (var i = 0; i < states.Length; i++)
        {
            var item = Volatile.Read(ref _slots[i]);
            states[i] = item is null ? schedule[i] : new UnitState(item.Unit, item.Seed, item.Status);
        }

        return states;
    }
}
