# Expense Tracker

A private, self-hosted spending tracker for iPhone. Apple Pay purchases are recorded through an iOS Shortcuts automation. Other payments can be added by hand or set to repeat.

> Early development. It can receive payments from a shortcut, list them and sort them into categories. You can also add, edit and delete payments by hand, search them, see what each month cost, and set payments to repeat. It warns when a payment may have been saved twice, and lets you download your data.

## Planned features

- Record Apple Pay purchases automatically
- Add, edit and delete payments
- Recurring payments
- Monthly total and spending by category
- Export your data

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
