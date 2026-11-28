using Dapper;
using UnshackledWord.Application.Abstractions;
using UnshackledWord.Application.Features.AiKeys;

namespace UnshackledWord.Infrastructure.AiKeys;

/// <summary>Table <c>UserAiKeys</c> (migration 0060). Only <c>GetSealedAsync</c> (roadmap 0032.4) may select nonce, ciphertext and tag.</summary>
public sealed class AiKeyRepository : IAiKeyRepository
{
    private readonly IDbConnectionFactory _factory;

    public AiKeyRepository(IDbConnectionFactory factory)
    {
        _factory = factory;
    }

    public async Task<IReadOnlyList<AiKeyRecord>> ListForUserAsync(int userId, CancellationToken token = default)
    {
        using var connection = await _factory.CreateDbConnectionAsync(token);
        return (await connection.QueryAsync<AiKeyRecord>(new CommandDefinition(AiKeySql.ListForUser, new { UserId = userId }, cancellationToken: token))).ToList();
    }
}

public static class AiKeySql
{
    /// <summary>Metadata columns only; never "Nonce", "Ciphertext" or "Tag".</summary>
    private const string MetadataColumns = """
                                           k."Id"
                                                , k."UserId"
                                                , k."Profile"
                                                , k."Kind"
                                                , k."Host"
                                                , k."MasterKeyId"
                                                , k."Last4"
                                                , k."CreatedAt"
                                                , k."UpdatedAt"
                                                , k."LastUsedAt"
                                                , k."LastFailedAt"
                                                , k."LastFailure"
                                           """;

    public const string ListForUser = $"""
                                       SELECT {MetadataColumns}
                                       FROM "unshackled-word"."UserAiKeys" k
                                       WHERE 1=1
                                           AND k."UserId" = @UserId
                                       ORDER BY k."Profile"
                                       """;
}
