using UnshackledWord.Domain.WebApi.Elberfelder.GetStrongsSummary;

namespace UnshackledWord.Application.Features.StrongsStats;

public enum StrongsSummaryStatus
{
    Ok,
    Invalid,
    NotFound
}

public sealed record StrongsSummaryResult(StrongsSummaryStatus Status, GetStrongsSummaryResponse? Response = null);

public interface IStrongsSummaryService
{
    /// <summary>The summary of a Strong's number; <paramref name="includeProposals"/> (maintainers) adds unapproved German texts (roadmap 0036).</summary>
    Task<StrongsSummaryResult> GetAsync(string strongs, bool includeProposals = false, CancellationToken token = default);
}
