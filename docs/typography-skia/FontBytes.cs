// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.InteropServices;
using HarfBuzzSharp;

static class FontBytes
{
    // The native blob takes its own copy before we release the pin on the managed array.
    internal static Blob Copy(byte[] data)
    {
        var pin = GCHandle.Alloc(data, GCHandleType.Pinned);
        try
        {
            var blob = new Blob(pin.AddrOfPinnedObject(), data.Length, MemoryMode.Duplicate);
            if (blob.Length == data.Length) return blob;
            blob.Dispose();
            throw new InvalidDataException("Incomplete font copy");
        }
        finally { pin.Free(); }
    }
}
