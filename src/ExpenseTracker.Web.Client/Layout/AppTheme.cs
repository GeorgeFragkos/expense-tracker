using MudBlazor;

namespace ExpenseTracker.Web.Client.Layout;

/// <summary>The app's colours and text style, for light and dark mode.</summary>
public static class AppTheme
{
    /// <summary>The one theme the app uses. app.css repeats both backgrounds, for the moment before it loads.</summary>
    public static MudTheme Theme { get; } = new()
    {
        PaletteLight = new PaletteLight
        {
            Primary = "#17663f",
            PrimaryContrastText = "#ffffff",
            Background = "#eef2f0",
            Surface = "#f8faf9",
            TextPrimary = "#12231b",
            TextSecondary = "#52635a",
            InfoDarken = "#0b5c8a",
            WarningDarken = "#7a4a00",
            ErrorDarken = "#a8201a",
            LinesDefault = "#d5ded9",
            LinesInputs = "#6f8178",
            Divider = "#d5ded9"
        },
        PaletteDark = new PaletteDark
        {
            Primary = "#6fcf9a",
            PrimaryContrastText = "#0f1a15",
            Background = "#0f1a15",
            Surface = "#14221b",
            TextPrimary = "#eaf2ee",
            TextSecondary = "#a3b5ac",
            InfoDarken = "#8fc7f0",
            WarningDarken = "#ffc25c",
            ErrorDarken = "#ff9a90",
            LinesDefault = "#25352d",
            LinesInputs = "#7d9087",
            Divider = "#25352d"
        },
        LayoutProperties = new LayoutProperties { DefaultBorderRadius = "10px" },
        Typography = new Typography
        {
            // Use the device's own font, so no font is downloaded from another company.
            Default = new DefaultTypography { FontFamily = ["system-ui", "-apple-system", "sans-serif"] },
            H4 = new H4Typography { FontSize = "1.75rem", FontWeight = "600", LetterSpacing = "-0.02em" },
            H6 = new H6Typography { FontSize = "1.0625rem", FontWeight = "600" },
            Button = new ButtonTypography { FontSize = "1rem", FontWeight = "600", TextTransform = "none" }
        }
    };
}
