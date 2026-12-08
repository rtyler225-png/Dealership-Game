using System.Globalization;

namespace DealershipTycoon.Sim.Inventory;

/// <summary>
/// Generates realistic deterministic VINs without touching <see cref="Core.SimRandom"/>:
/// 17-character ISO 3779 VINs (with genuine NHTSA Mod-11 check digit at position 9 and standard
/// model-year code at position 10) for 1981+ models, and authentic 13-character classic VINs for pre-1981 models.
/// </summary>
public static class VinGenerator
{
    private const string VinLetters = "ABCDEFGHJKLMNPRSTUVWXYZ"; // ISO 3779 excludes I, O, Q
    private const string VinChars = "0123456789" + VinLetters;
    private const string YearCodes = "ABCDEFGHJKLMNPRSTVWXY123456789"; // 1980=A .. 2000=Y, 2001=1 .. 2009=9 (30-yr cycle)
    private static readonly int[] CheckWeights = [8, 7, 6, 5, 4, 3, 2, 10, 0, 9, 8, 7, 6, 5, 4, 3, 2];

    public static string Generate(
        int carId,
        int year,
        string modelId,
        string bodyType,
        string manufacturerId,
        string nationId,
        string drivetrain = "",
        string engineId = "")
    {
        string wmi = BuildWmi(manufacturerId, nationId);
        char bodyChar = BodyCode(bodyType);
        char driveChar = DriveCode(drivetrain);
        ulong specHash = StableHash($"{manufacturerId}|{modelId}|{engineId}|{drivetrain}");
        ulong carHash = StableHash($"{carId}|{year}|{modelId}|{manufacturerId}");

        char vds2 = VinLetters[(int)(specHash % (uint)VinLetters.Length)];
        char vds3 = VinChars[(int)((specHash >> 6) % (uint)VinChars.Length)];
        char vds4 = VinChars[(int)((specHash >> 12) % (uint)VinChars.Length)];
        char plant = VinLetters[(int)((specHash >> 18) % (uint)VinLetters.Length)];
        int serial = 100_000 + (int)(carHash % 899_999);
        string serialText = serial.ToString("D6", CultureInfo.InvariantCulture);

        if (year < 1981)
        {
            char yrDigit = (char)('0' + Math.Abs(year % 10));
            return $"{wmi[..2]}{bodyChar}{driveChar}{vds2}{yrDigit}{plant}{serialText}";
        }

        char yrCode = YearCode(year);
        Span<char> buf = stackalloc char[17];
        buf[0] = wmi[0];
        buf[1] = wmi[1];
        buf[2] = wmi[2];
        buf[3] = bodyChar;
        buf[4] = driveChar;
        buf[5] = vds2;
        buf[6] = vds3;
        buf[7] = vds4;
        buf[8] = '0'; // placeholder during check digit calc
        buf[9] = yrCode;
        buf[10] = plant;
        for (int i = 0; i < 6; i++)
        {
            buf[11 + i] = serialText[i];
        }

        buf[8] = ComputeCheckDigit(buf);
        return new string(buf);
    }

    public static bool IsValidCheckDigit(string vin)
    {
        if (string.IsNullOrWhiteSpace(vin) || vin.Length != 17)
        {
            return false;
        }

        for (int i = 0; i < vin.Length; i++)
        {
            char c = vin[i];
            if (c is 'I' or 'O' or 'Q' || Transliterate(c) < 0)
            {
                return false;
            }
        }

        return ComputeCheckDigit(vin.AsSpan()) == vin[8];
    }

    public static string FormatLabel(string vin, int year) =>
        year < 1981 ? "13-char pre-1981 serial" : "17-char ISO 3779 VIN";

    internal static ulong StableHash(string input)
    {
        ulong hash = 14695981039346656037UL;
        foreach (char c in input)
        {
            hash ^= c;
            hash *= 1099511628211UL;
        }
        return hash;
    }

    private static string BuildWmi(string manufacturerId, string nationId)
    {
        ulong h = StableHash(string.IsNullOrEmpty(manufacturerId) ? nationId : manufacturerId);
        char first = nationId.ToLowerInvariant() switch
        {
            "usa" => new[] { '1', '4', '5' }[h % 3],
            "japan" => 'J',
            "europe" => new[] { 'W', 'S', 'Z', 'Y', 'V' }[h % 5],
            "emerging" => new[] { 'K', '3' }[h % 2],
            _ => '1',
        };
        char second = VinLetters[(int)((h >> 5) % (uint)VinLetters.Length)];
        char third = VinLetters[(int)((h >> 11) % (uint)VinLetters.Length)];
        return new string([first, second, third]);
    }

    private static char BodyCode(string bodyType)
    {
        string lower = bodyType.ToLowerInvariant();
        if (lower.Contains("pickup") || lower.Contains("truck")) return 'P';
        if (lower.Contains("hatch")) return 'H';
        if (lower.Contains("wagon")) return 'W';
        if (lower.Contains("coupe") || lower.Contains("sport")) return 'C';
        if (lower.Contains("suv") || lower.Contains("utility") || lower.Contains("off")) return 'U';
        if (lower.Contains("van")) return 'V';
        return 'S';
    }

    private static char DriveCode(string drivetrain)
    {
        string lower = drivetrain.ToLowerInvariant();
        if (lower.Contains("4") || lower.Contains("four") || lower.Contains("awd")) return '4';
        if (lower.Contains("rwd")) return 'R';
        return 'F';
    }

    private static char YearCode(int year)
    {
        int offset = ((year - 1980) % YearCodes.Length + YearCodes.Length) % YearCodes.Length;
        return YearCodes[offset];
    }

    private static char ComputeCheckDigit(ReadOnlySpan<char> vin)
    {
        int sum = 0;
        for (int i = 0; i < 17; i++)
        {
            if (i == 8) continue;
            int val = Transliterate(vin[i]);
            if (val < 0) val = 0;
            sum += val * CheckWeights[i];
        }
        int rem = sum % 11;
        return rem == 10 ? 'X' : (char)('0' + rem);
    }

    private static int Transliterate(char c) => c switch
    {
        >= '0' and <= '9' => c - '0',
        'A' or 'J' => 1,
        'B' or 'K' or 'S' => 2,
        'C' or 'L' or 'T' => 3,
        'D' or 'M' or 'U' => 4,
        'E' or 'N' or 'V' => 5,
        'F' or 'W' => 6,
        'G' or 'P' or 'X' => 7,
        'H' or 'R' or 'Y' => 8,
        'Z' => 9,
        _ => -1,
    };
}
