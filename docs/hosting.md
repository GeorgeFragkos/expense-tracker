# Host it on Azure for free

The app runs on the **Free F1** plan of Azure App Service. It sleeps when nobody uses it, so the first page can take a while to open.

You need an [Azure account](https://azure.microsoft.com/free) and your own copy of this repository on GitHub.

## 1. Create the web app

In the [Azure portal](https://portal.azure.com), open **App Services** and choose **Create**, then **Web App**.

| Field | Value |
|---|---|
| Resource group | Create new: `expense-tracker` |
| Name | Any name. It becomes part of the public address |
| Publish | Code |
| Runtime stack | The newest .NET. The app brings its own copy, so the exact version does not matter |
| Operating system | Windows |
| Pricing plan | **Free F1**. Check this again before you select **Create** |

Do not add a database, Application Insights or continuous deployment.

## 2. Connect GitHub

Select the Cloud Shell icon `>_` at the top of the portal and choose **Bash**. Then run this with your own repository:

```
curl -fsSLO https://raw.githubusercontent.com/<owner>/<repository>/main/scripts/connect-azure.sh
bash connect-azure.sh <owner>/<repository>
```

The script:

- stops if the plan is not F1
- allows only HTTPS and turns off FTP
- creates a random setup code
- lets the `main` branch of your repository, and nothing else, update this one app. No password is stored

It ends with a list of values. In your GitHub repository, open **Settings**, **Secrets and variables**, **Actions**:

- Under **Secrets**, add `AZURE_CLIENT_ID`, `AZURE_TENANT_ID`, `AZURE_SUBSCRIPTION_ID` and `AZURE_APP_NAME`.
- Under **Variables**, add `DEPLOY_TO_AZURE` with the value `true`.

Repositories created before 15 July 2026 use an older name format. If the login step fails, turn on immutable subject claims in the repository's OIDC settings.

## 3. Deploy

Every change to `main` is tested and then deployed. To deploy the first time without a change, open **Actions**, **CI**, the latest run on `main`, and choose **Re-run all jobs**.

## 4. Create your login

1. In the portal, open your web app, then **Settings**, **Environment variables**.
2. Select `Setup__Code` and copy its value.
3. Open the app's address, enter the code, and choose your email and password.

The code works only once. Do this soon after the first deployment.

## Forgotten password

1. In **Environment variables**, add `Setup__AllowReset` with the value `true` and select **Apply**.
2. Open the app and set a new password. You need the setup code again. Your payments are kept, and other devices are logged out.
3. **Delete `Setup__AllowReset`** and select **Apply**. The app keeps asking for setup until you do.

## Where the data is

The database is in `C:\home\data\expense-tracker`. Azure keeps this folder when the app restarts or is updated. When an update changes the database, the app first saves a copy as `app.before-update.db`.

The free plan makes no backups. Deleting the web app deletes the data.

## Costs

F1 is free. When you move to a pay-as-you-go subscription, create a small budget alert under **Cost Management**. An alert only sends an email; it does not stop charges.
