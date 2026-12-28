using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ExpenseTracker.Web.Client.Layout;
using MudBlazor;
using MudBlazor.Utilities;

namespace ExpenseTracker.Tests;

public sealed class AppStyleTests(AppFactory factory) : IClassFixture<AppFactory>
{
    [Fact]
    public async Task Home_screen_icon_works_without_login()
    {
        var client = factory.CreateHttpsClient();
        var cancel = TestContext.Current.CancellationToken;

        var page = await client.GetStringAsync("/", cancel);
        Assert.Contains("href=\"manifest.webmanifest\"", page);
        Assert.Contains("href=\"icons/icon-180.png\"", page);

        using var response = await client.GetAsync("/manifest.webmanifest", cancel);
        Assert.Equal("application/manifest+json", response.Content.Headers.ContentType?.MediaType);
        var manifest = await response.Content.ReadFromJsonAsync<JsonElement>(cancel);
        Assert.Equal("standalone", manifest.GetProperty("display").GetString());

        var icons = manifest.GetProperty("icons").EnumerateArray().Select(icon => icon.GetProperty("src").GetString()!);
        foreach (var icon in icons.Append("/icons/icon-180.png"))
        {
            using var image = await client.GetAsync(icon, cancel);
            Assert.Equal(HttpStatusCode.OK, image.StatusCode);
            Assert.Equal("image/png", image.Content.Headers.ContentType?.MediaType);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Text_is_easy_to_read(bool dark)
    {
        Palette colours = dark ? AppTheme.Theme.PaletteDark : AppTheme.Theme.PaletteLight;

        Assert.All(
            [
                (colours.TextPrimary, colours.Background),
                (colours.TextSecondary, colours.Background),
                (colours.TextSecondary, colours.Surface),
                (colours.Primary, colours.Background),
                (colours.Primary, colours.Surface),
                (colours.PrimaryContrastText, colours.Primary),
                (new MudColor(colours.InfoDarken), colours.Background),
                (new MudColor(colours.WarningDarken), colours.Background),
                (new MudColor(colours.ErrorDarken), colours.Background)
            ],
            ((MudColor Text, MudColor Behind) pair) => Assert.InRange(Contrast(pair.Text, pair.Behind), 4.5, 21));
    }

    // The contrast formula from the web accessibility guidelines (WCAG 2).
    private static double Contrast(MudColor a, MudColor b)
    {
        var (light, dark) = (Math.Max(Luminance(a), Luminance(b)), Math.Min(Luminance(a), Luminance(b)));
        return (light + 0.05) / (dark + 0.05);
    }

    private static double Luminance(MudColor colour) =>
        (0.2126 * Linear(colour.R)) + (0.7152 * Linear(colour.G)) + (0.0722 * Linear(colour.B));

    private static double Linear(byte channel) =>
        channel / 255.0 is var value && value <= 0.04045 ? value / 12.92 : Math.Pow((value + 0.055) / 1.055, 2.4);
}
