# Expense Tracker

A private, self-hosted spending tracker for iPhone. Apple Pay purchases are recorded through an iOS Shortcuts automation. Other payments can be added by hand or set to repeat.

<p>
  <img src="docs/images/home.png" width="250" alt="Home screen with the month's total, spending by category and the latest payments">
  <img src="docs/images/recurring.png" width="250" alt="List of recurring payments with their next dates">
  <img src="docs/images/home-dark.png" width="250" alt="Home screen in dark mode">
</p>

The payments in these pictures are made up.

## Features

- Records Apple Pay purchases automatically through an iPhone shortcut
- Add, edit, delete and search payments
- Recurring payments, such as rent
- Monthly total and spending by category
- Remembers the category you chose for a shop
- Warns when a payment may have been saved twice
- Download a backup or a spreadsheet file
- One private login, light and dark mode

## Built with

.NET 11, ASP.NET Core, Blazor with MudBlazor, Aspire, and SQLite.

## Run it locally

You need the [.NET 11 SDK](https://dotnet.microsoft.com/download).

```
dotnet dev-certs https --trust
dotnet user-secrets set "Parameters:setup-code" "<your code>" --project src/ExpenseTracker.AppHost
dotnet run --project src/ExpenseTracker.AppHost
```

Choose your own setup code. The app asks for it once, when you create your login.

This opens the Aspire dashboard. Select the link next to `web` to open the app.

Run the tests with `dotnet test`.

The local database is stored in `data/`, which Git ignores.

After changing the tables, add a migration:

```
dotnet tool restore
dotnet ef migrations add <Name> --project src/ExpenseTracker.Web --output-dir Data/Migrations -- --Storage:Path data
```

On Windows, clone to a short path such as `C:\dev`. Very long paths can stop the tests from starting.

## Use it for real

1. [Host it on Azure for free](docs/hosting.md)
2. [Set up the iPhone shortcut](docs/shortcut-setup.md)

## Secrets

Never commit secrets. Use .NET user secrets for local development and environment variables when hosting. `.env` files are ignored by Git.

## License

[MIT](LICENSE)
