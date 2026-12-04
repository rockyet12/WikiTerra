using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.JSInterop;
using WikiTerra.Core.Abstractions;

namespace WikiTerra.Web.Components.Shared;

public sealed class RewardsState(
    AuthenticationStateProvider auth,
    IAchievementService achievements,
    IJSRuntime js)
{
    public RewardSummaryDto? Summary { get; private set; }

    public string? Title => Summary?.Title;

    public event Action? Changed;

    public async Task EnsureLoadedAsync()
    {
        if (Summary is not null) return;
        await RefreshAsync();
    }

    public async Task RefreshAsync()
    {
        try
        {
            var token = await ProgressOwner.ResolveTokenAsync(auth, js);
            Summary = token is null ? null : await achievements.EvaluateAsync(token);
        }
        catch (Exception)
        {
            Summary = null;
        }

        Changed?.Invoke();
    }

    public void Invalidate() => Summary = null;
}
