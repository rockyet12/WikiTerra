namespace WikiTerra.Core.Abstractions;

public sealed record AchievementDto(
    string Key,
    string Title,
    string Description,
    string Icon,
    string? TitleLabel,
    bool Unlocked,
    int Progress,
    int Target,
    int SortOrder);

public sealed record RewardSummaryDto(
    int Defeated,
    int Total,
    int TotalDeaths,
    bool Completed,
    DateTime? UpdatedAtUtc,
    string? Title,
    IReadOnlyList<AchievementDto> Achievements)
{
    public int UnlockedCount => Achievements.Count(a => a.Unlocked);
}

public interface IAchievementService
{
    Task<RewardSummaryDto> EvaluateAsync(string token, CancellationToken ct = default);
}
