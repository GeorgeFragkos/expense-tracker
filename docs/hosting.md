# Host it on Azure for free

The app runs on the **Free F1** plan of Azure App Service. It sleeps when nobody uses it, so the first page can take a while to open.

You need an [Azure account](https://azure.microsoft.com/free) and your own copy of this repository on GitHub.

## 1. Create the web app and connect GitHub

Open the [Azure portal](https://portal.azure.com), select the Cloud Shell icon `>_` at the top and choose **Bash**. Then run this with your own repository:

```
curl -fsSLO https://raw.githubusercontent.com/<owner>/<repository>/main/scripts/connect-azure.sh
bash connect-azure.sh <owner>/<repository>
```

The script:

- creates a Windows web app called `expense-tracker` on the free F1 plan in Italy North. To choose your own, add a name and a region at the end, for example `my-expenses westeurope`
- stops if the app is not free or does not run on Windows
- allows only HTTPS and turns off FTP
- creates a random setup code
- lets the `main` branch of your repository, and nothing else, update this one app. No password is stored

It ends with a list of values.

## 2. Add the values to GitHub

In your GitHub repository, open **Settings**, **Secrets and variables**, **Actions**:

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

## Back up

In the app, open **Settings**, **Download your data**, **Download full copy**. The file holds all your payments and a protected form of your password, so keep it somewhere private. The home screen reminds you when your last copy is more than 30 days old.

## Restore a backup

This replaces everything in the app with what was in the backup, including the password and shortcut key from that time.

1. In the portal, open your web app and select **Stop**.
2. Open **Development Tools**, **Advanced Tools**, **Go**. In the new page, open **Debug console**, **CMD**.
3. Go to the data folder:
   ```
   cd C:\home\data\expense-tracker
   ```
4. Keep the current database, in case you need it again:
   ```
   ren app.db app.old.db
   ```
   If the list also shows `app.db-journal`, rename it too, to `app.old.db-journal`. It belongs to the old database and would damage the new one.
5. Drag your backup file from your computer onto the file list. Then rename it, using its real name:
   ```
   ren expense-tracker-backup-2026-01-31.db app.db
   ```
6. In the portal, select **Start**, and open the app. If the backup comes from an older version, the app updates it.
7. Check your payments. Then delete `app.old.db`.

## Costs

F1 is free. When you move to a pay-as-you-go subscription, create a small budget alert under **Cost Management**. An alert only sends an email; it does not stop charges.
