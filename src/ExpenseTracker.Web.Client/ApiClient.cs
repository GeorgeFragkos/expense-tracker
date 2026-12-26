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

    private static async Task SendAsync(Func<Task<HttpResponseMessage>> send)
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

        using (response)
        {
            if (response.IsSuccessStatusCode)
            {
                return;
            }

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

/// <summary>A problem with a message that can be shown to the owner.</summary>
public class ApiException(string message) : Exception(message);

/// <summary>The session has ended, so the owner must sign in again.</summary>
public sealed class SignInRequiredException() : ApiException("Log in again to continue.");
