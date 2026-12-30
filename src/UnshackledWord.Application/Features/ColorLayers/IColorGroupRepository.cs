using UnshackledWord.Domain.WebApi.ColorLayers;

namespace UnshackledWord.Application.Features.ColorLayers;

public interface IColorGroupRepository
{
    /// <summary>All groups by name, without their keys and layers.</summary>
    Task<IReadOnlyList<ColorGroupResponse>> ListAsync(CancellationToken token = default);

    /// <summary>One group with its keys and the layers that use it; null when there is none.</summary>
    Task<ColorGroupResponse?> GetAsync(int groupId, CancellationToken token = default);

    /// <summary>The id of the new group.</summary>
    Task<int> CreateAsync(int userId, string name, string? description, IReadOnlyList<string> keys, CancellationToken token = default);

    Task<ColorWriteStatus> UpdateAsync(int userId, int groupId, string name, string? description, IReadOnlyList<string> keys, CancellationToken token = default);

    /// <summary><see cref="ColorWriteStatus.InUse"/> while a rule names the group.</summary>
    Task<ColorWriteStatus> DeleteAsync(int groupId, CancellationToken token = default);
}
