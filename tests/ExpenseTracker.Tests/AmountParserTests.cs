using System.Globalization;
using ExpenseTracker.Web.Client.Money;

namespace ExpenseTracker.Tests;

public sealed class AmountParserTests
{
    [Theory]
    [InlineData("12,50", 1250)]
    [InlineData("12.50", 1250)]
    [InlineData("€12.50", 1250)]
    [InlineData("12,50 €", 1250)]
    [InlineData("12,50\u00A0€", 1250)]
    [InlineData("EUR 12.50", 1250)]
    [InlineData("12.50 EUR", 1250)]
    [InlineData("  12.50\n", 1250)]
    [InlineData("12,5", 1250)]
    [InlineData("0,05", 5)]
    [InlineData("7", 700)]
    [InlineData("0", 0)]
    [InlineData("1234,56", 123456)]
    [InlineData("1.234,56", 123456)]
    [InlineData("1,234.56", 123456)]
    [InlineData("1 234,56", 123456)]
    [InlineData("1\u00A0234,56", 123456)]
    [InlineData("1\u202F234,56", 123456)]
    [InlineData("1.234", 123400)]
    [InlineData("1,000,000.00", 100000000)]
    public void Reads_amount(string text, long expected)
    {
        Assert.True(AmountParser.TryParseCents(text, out var cents));
        Assert.Equal(expected, cents);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("€")]
    [InlineData("abc")]
    [InlineData("-5")]
    [InlineData("$12.50")]
    [InlineData("12.50 USD")]
    [InlineData("12,,5")]
    [InlineData("12.")]
    [InlineData(",50")]
    [InlineData("1.234.56")]
    [InlineData("1,234,56")]
    [InlineData("1.234 567")]
    [InlineData("12 50")]
    [InlineData("12.50 3.00")]
    [InlineData("0.123")]
    [InlineData("1234.567")]
    [InlineData("1000000.01")]
    [InlineData("99999999999999999999")]
    [InlineData("١٢")]
    public void Rejects_text_it_cannot_trust(string? text)
    {
        Assert.False(AmountParser.TryParseCents(text, out var cents));
        Assert.Equal(0, cents);
    }

    [Theory]
    [InlineData(123456, "1.234,56\u00A0€")]
    [InlineData(5, "0,05\u00A0€")]
    [InlineData(0, "0,00\u00A0€")]
    public void Formats_the_same_in_every_language(long cents, string expected)
    {
        var original = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("el-GR");

            Assert.Equal(expected, AmountParser.Format(cents));
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }

    [Theory]
    [InlineData(5)]
    [InlineData(123456)]
    [InlineData(100000000)]
    public void Reads_back_what_it_formats(long cents)
    {
        Assert.True(AmountParser.TryParseCents(AmountParser.Format(cents), out var read));
        Assert.Equal(cents, read);
    }
}
