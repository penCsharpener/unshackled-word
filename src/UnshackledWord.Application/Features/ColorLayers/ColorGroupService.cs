using UnshackledWord.Domain.WebApi.ColorLayers;

namespace UnshackledWord.Application.Features.ColorLayers;

/// <summary>The word groups (roadmap 0045). Who may write is checked by the endpoints.</summary>
public sealed class ColorGroupService
{
    private readonly IColorGroupRepository _repository;

    public ColorGroupService(IColorGroupRepository repository)
    {
        _repository = repository;
    }

    public async Task<ColorGroupsResponse> ListAsync(CancellationToken token = default) =>
        new() { Groups = (await _repository.ListAsync(token)).ToList() };

    public Task<ColorGroupResponse?> GetAsync(int groupId, CancellationToken token = default) => _repository.GetAsync(groupId, token);

    public Task<int> CreateAsync(int userId, SaveColorGroupRequest request, CancellationToken token = default) =>
        _repository.CreateAsync(userId, request.Name.Trim(), TrimToNull(request.Description), Normalize(request.Keys), token);

    public Task<ColorWriteStatus> UpdateAsync(int userId, UpdateColorGroupRequest request, CancellationToken token = default) =>
        _repository.UpdateAsync(userId, request.Id, request.Name.Trim(), TrimToNull(request.Description), Normalize(request.Keys), token);

    public Task<ColorWriteStatus> DeleteAsync(int groupId, CancellationToken token = default) => _repository.DeleteAsync(groupId, token);

    /// <summary>The keys as they are stored; the validator has refused anything that is none.</summary>
    private static List<string> Normalize(IEnumerable<string> keys) =>
        keys.Select(k => ColorRuleMatcher.NormalizeKey(k)!).Distinct(StringComparer.Ordinal).ToList();

    private static string? TrimToNull(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();
}
