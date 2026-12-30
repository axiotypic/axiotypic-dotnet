// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Axiotypic.Statistics.Bayesian;

internal static class HunterData
{
    internal static string Verify(string csv)
    {
        // Second reading of Christensen, Table 13.5, p. 499. Read down each column in the two panels.
        ReadOnlySpan<double> age = [
            65.8, 62.5, 60.8, 58.8, 57.0, 55.5, 54.7, 53.8, 50.5, 48.5, 46.7, 41.4, 39.7, 39.5, 39.0, 36.7, 34.5, 35.0, 32.6,
            32.7, 32.0, 32.0, 31.0, 29.8, 30.0, 28.0, 26.7, 24.2, 22.0, 21.5, 21.0, 19.9, 18.0, 17.0, 16.5, 17.0, 56.0, 20.0];
        ReadOnlySpan<int> kills = [
            17, 30, 3, 29, 3, 30, 45, 34, 16, 33, 37, 10, 33, 6, 2, 10, 24, 3, 0,
            34, 12, 2, 2, 5, 9, 2, 1, 0, 1, 3, 1, 0, 0, 0, 1, 0, 19, 2];
        ReadOnlySpan<int> trips = [
            64, 105, 24, 48, 9, 97, 107, 37, 97, 64, 48, 17, 72, 12, 11, 28, 46, 33, 8,
            70, 45, 12, 11, 18, 22, 4, 13, 10, 16, 31, 7, 32, 8, 3, 12, 3, 47, 11];

        var normalized = csv.ReplaceLineEndings("\n");
        using var reader = new StringReader(normalized);
        if (reader.ReadLine() != "row,age,trips,kills" || age.Length != 38 || trips.Length != 38 || kills.Length != 38)
        {
            throw new InvalidDataException("C45 needs age, trips and kills for 38 hunters.");
        }

        var total = 0;
        for (var i = 0; i < age.Length; i++)
        {
            var row = string.Create(CultureInfo.InvariantCulture, $"{i + 1},{age[i]:F1},{trips[i]},{kills[i]}");
            if (reader.ReadLine() != row)
            {
                throw new InvalidDataException($"C45 readings disagree at hunter {i + 1}.");
            }

            total += trips[i];
        }

        if (reader.ReadLine() is not null || total != 1302)
        {
            throw new InvalidDataException("C45 needs exactly 38 hunters and 1302 trips.");
        }

        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(normalized)));
    }
}
