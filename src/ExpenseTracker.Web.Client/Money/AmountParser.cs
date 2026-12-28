using System.Globalization;
using System.Text.RegularExpressions;

namespace ExpenseTracker.Web.Client.Money;

/// <summary>Reads and writes euro amounts. Amounts are whole cents, so nothing is lost to rounding.</summary>
public static partial class AmountParser
{
    // One million euros. Anything above is far more likely to be a mistake than a payment.
    private const long MaxCents = 100_000_000;

    /// <summary>
    /// Reads an amount such as "12,50 €" or "1.234,56". Returns false when the text is unclear,
    /// because a wrong amount is worse than asking the owner.
    /// </summary>
    public static bool TryParseCents(string? text, out long cents)
    {
        cents = 0;
        var match = Amount().Match(text?.Trim() ?? "");
        if (!match.Success)
        {
            return false;
        }

        // The same sign cannot separate both thousands and cents, as in "1.234.56".
        var separator = match.Groups["thousands"];
        var point = match.Groups["point"];
        if (separator.Success && point.Success && separator.Value == point.Value)
        {
            return false;
        }

        var euros = string.Concat(match.Groups["euros"].Value.Where(char.IsAsciiDigit));
        var fraction = match.Groups["cents"].Value.PadRight(2, '0');
        if (!long.TryParse(euros + fraction, NumberStyles.None, CultureInfo.InvariantCulture, out var total) || total > MaxCents)
        {
            return false;
        }

        cents = total;
        return true;
    }

    /// <summary>Writes an amount such as "1.234,56 €", the same in every language.</summary>
    public static string Format(long cents) => (cents / 100m).ToString("N2", Euros) + "\u00A0€";

    private static readonly NumberFormatInfo Euros = new() { NumberDecimalSeparator = ",", NumberGroupSeparator = "." };

    // Three digits after a single separator are thousands, so "1.234" is 1234 euros.
    // A space counts only as a thousands separator. "12 50" is unclear, so it does not match.
    [GeneratedRegex("""
        ^(?:(?:€|EUR)\s*)?
        (?<euros>[1-9][0-9]{0,2}(?<thousands>[.,\s])[0-9]{3}(?:\k<thousands>[0-9]{3})*|[0-9]+)
        (?:(?<point>[.,])(?<cents>[0-9]{1,2}))?
        (?:\s*(?:€|EUR))?\z
        """, RegexOptions.IgnorePatternWhitespace)]
    private static partial Regex Amount();
}
