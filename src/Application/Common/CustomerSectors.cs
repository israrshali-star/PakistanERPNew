namespace PakistanAccountingERP.Application.Common;

public static class CustomerSectors
{
    public static readonly string[] All =
    [
        "Elastic",
        "Hoisery",
        "Jai Namaz",
        "Kniting",
        "Water Jet",
        "Trader",
        "Lycra",
        "Power Loom",
        "Others"
    ];

    public static bool TryNormalize(string? value, out string? sector)
    {
        sector = null;
        if (string.IsNullOrWhiteSpace(value))
        {
            return true;
        }

        var trimmed = value.Trim();
        if (string.Equals(trimmed, "Power Looms", StringComparison.OrdinalIgnoreCase))
        {
            sector = "Power Loom";
            return true;
        }

        var match = All.FirstOrDefault(item =>
            string.Equals(item, trimmed, StringComparison.OrdinalIgnoreCase));
        if (match is null)
        {
            return false;
        }

        sector = match;
        return true;
    }
}
