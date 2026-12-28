using System.Net;
using System.Net.Http.Json;
using ExpenseTracker.Web.Client.Contracts;

namespace ExpenseTracker.Web.Client;

/// <summary>The only class in the browser app that calls the server.</summary>
public sealed class ApiClient(HttpClient http)
{
    /// <summary>Asks which screen to show first.</summary>
    public async Task<AuthState> GetAuthStateAsync() =>
        (await http.GetFromJsonAsync<AuthState>("api/auth/state"))!;

    /// <summary>Sets the app up and signs in.</summary>
    public Task SetUpAsync(SetupRequest request) => SendAsync(() => http.PostAsJsonAsync("api/auth/setup", request));

    /// <summary>Signs in.</summary>
    public Task LoginAsync(LoginRequest request) => SendAsync(() => http.PostAsJsonAsync("api/auth/login", request));

    /// <summary>Signs out on this device.</summary>
    public Task LogoutAsync() => SendAsync(() => http.PostAsync("api/auth/logout", null));

    /// <summary>Gets what was spent in a month such as "2026-12", or in this month.</summary>
    public Task<MonthSummary> GetSummaryAsync(string? month = null) =>
        SendAsync<MonthSummary>(() => http.GetAsync("api/summary" + (month is null ? "" : $"?month={month}")));

    /// <summary>Gets part of the payment list, newest first. Leave a filter out to include everything.</summary>
    public Task<PaymentPage> GetPaymentsAsync(
        int skip, int take, string? search = null, int? categoryId = null, bool review = false)
    {
        var url = $"api/payments?skip={skip}&take={take}&review={(review ? "true" : "false")}";
        if (!string.IsNullOrWhiteSpace(search))
        {
            url += $"&search={Uri.EscapeDataString(search)}";
        }

        if (categoryId is { } id)
        {
            url += $"&categoryId={id}";
        }

        return SendAsync<PaymentPage>(() => http.GetAsync(url));
    }

    /// <summary>Gets one payment.</summary>
    public Task<PaymentItem> GetPaymentAsync(Guid id) => SendAsync<PaymentItem>(() => http.GetAsync($"api/payments/{id}"));

    /// <summary>Adds a payment.</summary>
    public Task AddPaymentAsync(SavePayment payment) => SendAsync(() => http.PostAsJsonAsync("api/payments", payment));

    /// <summary>Changes a payment.</summary>
    public Task ChangePaymentAsync(Guid id, SavePayment payment) =>
        SendAsync(() => http.PutAsJsonAsync($"api/payments/{id}", payment));

    /// <summary>Deletes a payment. It can still be restored.</summary>
    public Task DeletePaymentAsync(Guid id) => SendAsync(() => http.DeleteAsync($"api/payments/{id}"));

    /// <summary>Brings a deleted payment back.</summary>
    public Task RestorePaymentAsync(Guid id) => SendAsync(() => http.PostAsync($"api/payments/{id}/restore", null));

    /// <summary>Gets the payments that may have been saved twice, newest first.</summary>
    public Task<List<DuplicatePair>> GetDuplicatesAsync() =>
        SendAsync<List<DuplicatePair>>(() => http.GetAsync("api/duplicates"));

    /// <summary>Keeps both payments and does not ask about them again.</summary>
    public Task DismissDuplicateAsync(Guid firstId, Guid secondId) =>
        SendAsync(() => http.PostAsJsonAsync("api/duplicates/dismiss", new DismissDuplicate(firstId, secondId)));

    /// <summary>Gets the repeating payments, with the next one due first.</summary>
    public Task<List<RecurringItem>> GetRecurringAsync() =>
        SendAsync<List<RecurringItem>>(() => http.GetAsync("api/recurring"));

    /// <summary>Adds a repeating payment, and the payments that are already due.</summary>
    public Task AddRecurringAsync(SaveRecurring recurring) =>
        SendAsync(() => http.PostAsJsonAsync("api/recurring", recurring));

    /// <summary>Changes a repeating payment. Past payments stay as they are.</summary>
    public Task ChangeRecurringAsync(int id, SaveRecurring recurring) =>
        SendAsync(() => http.PutAsJsonAsync($"api/recurring/{id}", recurring));

    /// <summary>Stops adding payments until it is resumed.</summary>
    public Task PauseRecurringAsync(int id) => SendAsync(() => http.PostAsync($"api/recurring/{id}/pause", null));

    /// <summary>Adds payments again, from today.</summary>
    public Task ResumeRecurringAsync(int id) => SendAsync(() => http.PostAsync($"api/recurring/{id}/resume", null));

    /// <summary>Deletes a repeating payment. Past payments are kept.</summary>
    public Task DeleteRecurringAsync(int id) => SendAsync(() => http.DeleteAsync($"api/recurring/{id}"));

    /// <summary>Gets the category remembered for a shop, or the fallback.</summary>
    public Task<CategoryItem> SuggestCategoryAsync(string merchant) =>
        SendAsync<CategoryItem>(() => http.GetAsync($"api/categories/suggestion?merchant={Uri.EscapeDataString(merchant)}"));

    /// <summary>Gets all categories, with the fallback last.</summary>
    public Task<List<CategoryItem>> GetCategoriesAsync() =>
        SendAsync<List<CategoryItem>>(() => http.GetAsync("api/categories"));

    /// <summary>Adds a category.</summary>
    public Task AddCategoryAsync(string name) =>
        SendAsync(() => http.PostAsJsonAsync("api/categories", new SaveCategory(name)));

    /// <summary>Renames a category.</summary>
    public Task RenameCategoryAsync(int id, string name) =>
        SendAsync(() => http.PutAsJsonAsync($"api/categories/{id}", new SaveCategory(name)));

    /// <summary>Deletes a category. Its payments move to the fallback.</summary>
    public Task DeleteCategoryAsync(int id) => SendAsync(() => http.DeleteAsync($"api/categories/{id}"));

    /// <summary>Asks when the shortcut key was created and last used.</summary>
    public Task<CaptureKeyInfo> GetCaptureKeyAsync() => SendAsync<CaptureKeyInfo>(() => http.GetAsync("api/capture-key"));

    /// <summary>Creates a new shortcut key. The old one stops working.</summary>
    public Task<NewCaptureKey> ReplaceCaptureKeyAsync() =>
        SendAsync<NewCaptureKey>(() => http.PostAsync("api/capture-key", null));

    /// <summary>Gets the time zone and the time of the last full copy.</summary>
    public Task<SettingsInfo> GetSettingsAsync() => SendAsync<SettingsInfo>(() => http.GetAsync("api/settings"));

    /// <summary>Changes the time zone that decides what "today" is.</summary>
    public Task SaveTimeZoneAsync(string timeZoneId) =>
        SendAsync(() => http.PutAsJsonAsync("api/settings/time-zone", new SaveTimeZone(timeZoneId)));

    /// <summary>Gets all payments as a file for spreadsheets.</summary>
    public Task<DownloadedFile> DownloadPaymentsAsync() => DownloadAsync("api/export/csv");

    /// <summary>Gets a full copy of the database.</summary>
    public Task<DownloadedFile> DownloadDatabaseAsync() => DownloadAsync("api/export/database");

    /// <summary>Tells the server that the full copy was saved, so the reminder can wait.</summary>
    public Task ConfirmBackupAsync() => SendAsync(() => http.PostAsync("api/export/database/saved", null));

    private async Task<DownloadedFile> DownloadAsync(string url)
    {
        using var response = await GetResponseAsync(() => http.GetAsync(url));
        var headers = response.Content.Headers;
        return new DownloadedFile(
            headers.ContentDisposition?.FileNameStar ?? "download",
            headers.ContentType?.MediaType ?? "application/octet-stream",
            await response.Content.ReadAsByteArrayAsync());
    }

    private static async Task<T> SendAsync<T>(Func<Task<HttpResponseMessage>> send)
    {
        using var response = await GetResponseAsync(send);
        return (await response.Content.ReadFromJsonAsync<T>())!;
    }

    private static async Task SendAsync(Func<Task<HttpResponseMessage>> send) => (await GetResponseAsync(send)).Dispose();

    /// <summary>Returns only successful responses. Anything else becomes a message for the owner.</summary>
    private static async Task<HttpResponseMessage> GetResponseAsync(Func<Task<HttpResponseMessage>> send)
    {
        HttpResponseMessage response;
        try
        {
            response = await send();
        }
        catch (HttpRequestException)
        {
            throw new ApiException("The server could not be reached. Check your connection, then try again.");
        }

        if (response.IsSuccessStatusCode)
        {
            return response;
        }

        using (response)
        {
            // Only the server's own explanations have a detail. A plain 401 means the session has ended.
            var detail = response.Content.Headers.ContentType?.MediaType == "application/problem+json"
                ? (await response.Content.ReadFromJsonAsync<Problem>())?.Detail
                : null;

            throw response.StatusCode switch
            {
                HttpStatusCode.TooManyRequests => new ApiException("Too many tries. Wait a minute, then try again."),
                HttpStatusCode.Unauthorized when detail is null => new SignInRequiredException(),
                HttpStatusCode.BadRequest when detail is null => new ApiException("Check the details, then try again."),
                _ => new ApiException(detail ?? "Something went wrong. Try again in a moment.")
            };
        }
    }

    private sealed record Problem(string? Detail);
}

/// <summary>A file from the server, ready to be saved on this device.</summary>
public sealed record DownloadedFile(string Name, string Type, byte[] Content);

/// <summary>A problem with a message that can be shown to the owner.</summary>
public class ApiException(string message) : Exception(message);

/// <summary>The session has ended, so the owner must sign in again.</summary>
public sealed class SignInRequiredException() : ApiException("Log in again to continue.");
