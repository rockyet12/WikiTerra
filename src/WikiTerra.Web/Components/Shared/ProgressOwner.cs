using System.Security.Claims;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.JSInterop;

namespace WikiTerra.Web.Components.Shared;

public static class ProgressOwner
{
    public const string CookieName = "wikiterra_token";

    public static async Task<bool> IsAuthenticatedAsync(AuthenticationStateProvider auth)
    {
        var state = await auth.GetAuthenticationStateAsync();
        return state.User.Identity?.IsAuthenticated == true;
    }

    public static async Task<string?> ResolveTokenAsync(
        AuthenticationStateProvider auth, IJSRuntime js)
    {
        var state = await auth.GetAuthenticationStateAsync();
        var identifier = state.User.FindFirstValue(ClaimTypes.NameIdentifier);

        if (state.User.Identity?.IsAuthenticated == true && int.TryParse(identifier, out var userId))
            return $"user:{userId}";

        try
        {
            var module = await js.InvokeAsync<IJSObjectReference>("import", "./js/site.js");
            return await module.InvokeAsync<string>("getOrCreateToken", CookieName);
        }
        catch (JSDisconnectedException) { }
        catch (InvalidOperationException) { }
        catch (JSException) { }

        return null;
    }
}
