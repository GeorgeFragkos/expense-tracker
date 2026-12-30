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

## The iPhone shortcut

Wallet shows a notification for each Apple Pay payment, online or in a shop. The shortcut starts by itself when that notification arrives and sends its text to the tracker:

1. **Trigger:** a notification from the **Wallet** app, with no filter. It runs without asking.
2. **Current Date**
3. **Format Date:** ISO 8601, with the time.
4. **Get Contents of URL:** sends a `POST` request to `https://<your address>/api/capture`, with your key in the `X-Capture-Key` header and this JSON:

| Field | Value | Example |
|---|---|---|
| `merchant` | notification **Subtitle** | `Test Shop` |
| `amount` | notification **Body** | `5,00 €` |
| `card` | notification **Title** | `Test Card` |
| `occurredAt` | **Formatted Date** | `2026-01-31T18:30:00+02:00` |

You need iOS 27 or later.

### Create it with a prompt

In the Shortcuts app, create a new shortcut and paste this where you describe what it should do. Replace `YOUR-ADDRESS` first, but **leave `PASTE-KEY-HERE` as it is**, so your key stays out of the prompt.

```text
Create a shortcut named "Log Wallet Notification" that runs automatically.

Automation trigger:
- When I receive a notification from the Wallet app. Only Wallet, no other app.
- Do not add any filter on the title, subtitle or body.
- Enabled: on. Notify: off. Run immediately, without asking me.

Actions, in exactly this order:
1. Current Date.
2. Format Date. Date: the Current Date from action 1. Date Format: ISO 8601. Include ISO 8601 Time: on.
3. Get Contents of URL, with these settings:
   - URL: https://YOUR-ADDRESS/api/capture
   - Method: POST
   - Headers: one header named X-Capture-Key with the value PASTE-KEY-HERE
   - Request Body: JSON, with exactly these four fields, all of type Text:
     - merchant = the Subtitle of the notification that started this automation
     - amount = the Body of the notification that started this automation
     - card = the Title of the notification that started this automation
     - occurredAt = the Formatted Date from action 2

Use the notification's real values as variables, not typed words. Type the field names exactly as written, with a capital A in occurredAt. Send the amount exactly as it is. Do not add other actions, questions, alerts or messages.
```

Then finish it yourself:

1. In the tracker, open **Settings**, select **Create key**, then **Copy key**.
2. In the shortcut, replace `PASTE-KEY-HERE` with the key.
3. Compare the result with the list above, because the AI can make mistakes. Check that there is no filter under the trigger and that **Enabled** is on.

The [setup guide](docs/shortcut-setup.md) explains how to build it by hand and what to do if a payment is missing.

## Use it for real

1. [Host it on Azure for free](docs/hosting.md)
2. [Set up the iPhone shortcut](docs/shortcut-setup.md)

## Secrets

Never commit secrets. Use .NET user secrets for local development and environment variables when hosting. `.env` files are ignored by Git.

## License

[MIT](LICENSE)
