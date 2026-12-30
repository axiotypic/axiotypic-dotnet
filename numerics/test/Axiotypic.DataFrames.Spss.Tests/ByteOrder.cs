// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers.Binary;

namespace Axiotypic.DataFrames.Spss.Tests;

// Turns a little-endian file into the same file with the other byte order. It reads the records by itself, so that a fault
// in the reader cannot hide here.
internal static class ByteOrder
{
    internal static byte[] Swap(byte[] file)
    {
        byte[] bytes = [.. file];
        int position = 64;
        bool isCompressed = BinaryPrimitives.ReadInt32LittleEndian(file.AsSpan(72)) == 1;
        Reverse(4, 5);
        Reverse(8, 1);
        position = 176;
        var isText = new List<bool>(); // One for each cell of 8 bytes in a row.
        int type;
        do
        {
            type = Int32();
            switch (type)
            {
                case 2:
                    int width = Int32();
                    int hasLabel = Int32();
                    int missing = Math.Abs(Int32());
                    isText.Add(width > 0 || (width < 0 && isText[^1]));
                    Reverse(4, 2);
                    position += 8;
                    if (hasLabel == 1)
                    {
                        int labelLength = Int32();
                        position += (labelLength + 3) / 4 * 4;
                    }

                    Reverse(8, isText[^1] ? 0 : missing);
                    position += isText[^1] ? 8 * missing : 0;
                    break;
                case 3:
                    int count = Int32();
                    var values = new List<int>();
                    for (int i = 0; i < count; i++)
                    {
                        values.Add(position);
                        position += 8;
                        position += (file[position] + 8) / 8 * 8;
                    }

                    _ = Int32();
                    int variables = Int32();
                    int first = Int32();
                    Reverse(4, variables - 1);
                    foreach (int value in isText[first - 1] ? [] : values)
                    {
                        bytes.AsSpan(value, 8).Reverse();
                    }

                    break;
                case 7:
                    int subtype = Int32();
                    int size = Int32();
                    int length = Int32();
                    if (subtype == 3)
                    {
                        // The seventh number says which byte order the file has.
                        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(position + 24), 1);
                    }

                    if (size is 4 or 8)
                    {
                        Reverse(size, length);
                    }
                    else if (subtype is 21 or 22)
                    {
                        // Codes of long texts. Their numbers stand between texts of any length.
                        for (int end = position + length; position < end;)
                        {
                            Skip(Int32()); // The name.
                            if (subtype == 21)
                            {
                                _ = Int32();
                                for (int texts = 2 * Int32(); texts > 0; texts--)
                                {
                                    Skip(Int32());
                                }
                            }
                            else
                            {
                                int codes = file[position++];
                                Skip(codes * Int32());
                            }
                        }
                    }
                    else
                    {
                        position += size * length;
                    }

                    break;
                case 999:
                    _ = Int32();
                    break;
                default:
                    throw new InvalidOperationException($"The fixture has a record of type {type}, which this does not know.");
            }
        }
        while (type != 999);

        int cell = 0;
        while (position < file.Length)
        {
            var codes = isCompressed ? file.AsSpan(position, 8) : [253];
            position += isCompressed ? 8 : 0;
            foreach (byte code in codes)
            {
                if (code == 253)
                {
                    bool text = isText[cell % isText.Count];
                    Reverse(8, text ? 0 : 1);
                    position += text ? 8 : 0;
                }

                cell += code is 0 or 252 ? 0 : 1;
            }
        }

        return bytes;

        int Int32()
        {
            int value = BinaryPrimitives.ReadInt32LittleEndian(file.AsSpan(position));
            Reverse(4, 1);
            return value;
        }

        void Skip(int count) => position += count;

        void Reverse(int size, int count)
        {
            for (int i = 0; i < count; i++, position += size)
            {
                bytes.AsSpan(position, size).Reverse();
            }
        }
    }
}
