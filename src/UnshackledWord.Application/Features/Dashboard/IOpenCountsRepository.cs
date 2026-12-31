using UnshackledWord.Domain.WebApi.Maintainer;

namespace UnshackledWord.Application.Features.Dashboard;

public interface IOpenCountsRepository
{
    Task<OpenCountsResponse> GetAsync(CancellationToken token = default);
}
