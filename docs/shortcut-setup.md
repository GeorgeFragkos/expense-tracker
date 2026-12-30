# Set up the iPhone shortcut

Wallet shows a notification for each Apple Pay payment. An automation in the Shortcuts app reads it and sends the payment to your tracker.

You need iOS 27 or later, Wallet notifications turned on, and the app [running online](hosting.md).

To have the Shortcuts app build it for you, use the [prompt in the README](../README.md#create-it-with-a-prompt). The steps below build it by hand.

## 1. Create a key

Open your tracker in Safari on the iPhone, go to **Settings** and select **Create key**, then **Copy key**. The key is shown only once. It can add payments but not read them.

## 2. Create the automation

1. In **Shortcuts**, open **Automation** and select **+**.
2. Choose **Notification**, then the **Wallet** app only. Your bank's app sends its own notification, and using both would record each payment twice.
3. Choose **Run Immediately**.
4. Create a new blank automation.
5. Do not add a filter under the trigger. An empty or wrong filter stops the automation.

## 3. Add the actions, in this order

**Format Date**
- Date: **Current Date**
- Date Format: **ISO 8601**, with **Include ISO 8601 Time** on

**Append to Note** (optional, a safety copy if the tracker cannot be reached)
- Text: the formatted date, then the notification's **Title**, **Subtitle** and **Body**
- Choose a note, for example "Payments"

**Get Contents of URL**
- URL: `https://<your address>/api/capture`
- Method: **POST**
- Headers: add `X-Capture-Key` and paste your key
- Request Body: **JSON**, with these four **Text** fields:

| Key | Value |
|---|---|
| `merchant` | the notification's **Subtitle** |
| `amount` | the notification's **Body** |
| `card` | the notification's **Title** |
| `occurredAt` | **Formatted Date** |

## 4. Check it

After your next payment, open **Payments** in the tracker. The play button is not a real test, because there is no notification to read.

If the payment is missing:

- Look under the trigger. If it says **Configure "Title" to enable this automation**, or shows a line such as **Title contains**, remove that line with **(−)**.
- Open the trigger's settings and check that **Enabled** is on.
- Check that Wallet showed a notification for the payment.
- Check the address, the key and the four field names.
- If you use the note, compare with it. Add the missing payment by hand.

Good to know:

- **Needs review** means that something could not be read. The original text is shown below it.
- In **Settings**, **Last used** shows when a payment last arrived.
- Refunds and declined payments can also send a notification. Check these yourself.

## Keep the key private

Do not share the shortcut or a screenshot of it, because the key is inside. If someone sees it, select **Replace key** in Settings and paste the new one into the shortcut.
