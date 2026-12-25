using System.Data;
using Dapper;
using UnshackledWord.Application.Abstractions;
using UnshackledWord.Application.Features.PrintLayouts;

namespace UnshackledWord.Infrastructure.PrintLayouts;

/// <summary>All Elb1871 words in reading order, for the page estimate of printed editions (roadmap 0040.9).</summary>
public sealed class PrintBibleTextReader : IPrintBibleTextReader
{
    private readonly IDbConnectionFactory _factory;

    public PrintBibleTextReader(IDbConnectionFactory factory)
    {
        _factory = factory;
    }

    public async Task<IEnumerable<PrintTextWord>> ReadAsync(CancellationToken token = default)
    {
        using var connection = await _factory.CreateDbConnectionAsync(token);

        return await ReadAsync(connection, null, token);
    }

    public static async Task<IEnumerable<PrintTextWord>> ReadAsync(IDbConnection connection, IDbTransaction? transaction, CancellationToken token = default)
    {
        const string sql = """
                           SELECT ew."HebRefId"
                                , ew."PositionInVerse"
                                , ew."WordInContext"
                           FROM "unshackled-word"."Elb1871Words" ew
                           ORDER BY ew."HebRefId", ew."PositionInVerse"
                           """;

        return await connection.QueryAsync<PrintTextWord>(new CommandDefinition(sql, transaction: transaction, cancellationToken: token));
    }
}
