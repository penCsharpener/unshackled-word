using Dapper;
using UnshackledWord.Application.Abstractions;
using UnshackledWord.Application.Features.GrammarForms;

namespace UnshackledWord.Infrastructure.GrammarForms;

/// <summary>Dapper reads of <c>LemmaFormGroups</c> and <c>LemmaForms</c> for the public Grammatik endpoints (roadmap 0037.2).</summary>
public sealed class LemmaFormsReadRepository : ILemmaFormsReadRepository
{
    private const string GroupColumns = """
                                        g."Id"
                                             , g."Language"
                                             , g."LemmaKey"
                                             , g."BaseStrongs"
                                             , g."Lemma"
                                             , g."LemmaNoDiacritics"
                                             , g."Transliteration"
                                             , g."Gloss"
                                             , g."GlossDe"
                                             , g."PartOfSpeech"
                                             , array_to_string(g."Variants", E'\u001F') AS "Variants"
                                             , g."CountNt"
                                             , g."CountOt"
                                             , g."CountLxxConfirmed"
                                             , g."CountLxxProposed"
                                        """;

    // Npgsql hands arrays to Dapper as System.Array, which constructor mapping rejects: arrays travel as one joined string and are split here.
    private const char ArraySeparator = '\u001F';

    private readonly IDbConnectionFactory _factory;

    public LemmaFormsReadRepository(IDbConnectionFactory factory)
    {
        _factory = factory;
    }

    public async Task<IReadOnlyList<LemmaGroupInfo>> GetGroupsAsync(string? language, CancellationToken token = default)
    {
        const string sql = $"""
                            SELECT {GroupColumns}
                            FROM "unshackled-word"."LemmaFormGroups" g
                            WHERE 1=1
                                AND (@Language::text IS NULL OR g."Language" = @Language)
                            """;
        using var connection = await _factory.CreateDbConnectionAsync(token);
        var rows = await connection.QueryAsync<GroupRow>(new CommandDefinition(sql, new { Language = language }, cancellationToken: token));
        return [.. rows.Select(r => r.ToInfo())];
    }

    public async Task<IReadOnlyList<LemmaRenderingInfo>> GetRenderingsAsync(string? language, CancellationToken token = default)
    {
        // a materialized view that was never refreshed cannot be selected from
        const string populatedSql = """
                                    SELECT EXISTS (SELECT 1
                                                   FROM pg_matviews m
                                                   WHERE 1=1
                                                       AND m.schemaname = 'unshackled-word'
                                                       AND m.matviewname = 'StatsStrongsRenderings'
                                                       AND m.ispopulated)
                                    """;

        const string sql = """
                           SELECT r."StrongsBase"            AS "BaseStrongs"
                                , r."GermanKey"              AS "GermanKey"
                                , r."Pos"                    AS "Pos"
                                , SUM(r."SourceCount")::int  AS "Count"
                           FROM "unshackled-word"."StatsStrongsRenderings" r
                           WHERE 1=1
                               AND (@Lang::text IS NULL OR r."Lang" = @Lang)
                           GROUP BY r."StrongsBase", r."GermanKey", r."Pos"
                           """;
        var lang = language switch { null => null, "grc" => "G", _ => "H" };
        using var connection = await _factory.CreateDbConnectionAsync(token);
        if (!await connection.ExecuteScalarAsync<bool>(new CommandDefinition(populatedSql, cancellationToken: token)))
        {
            return [];
        }

        return [.. await connection.QueryAsync<LemmaRenderingInfo>(new CommandDefinition(sql, new { Lang = lang }, cancellationToken: token))];
    }

    public async Task<LemmaGroupInfo?> FindGroupAsync(string lemmaKey, CancellationToken token = default)
    {
        const string sql = $"""
                            SELECT {GroupColumns}
                            FROM "unshackled-word"."LemmaFormGroups" g
                            WHERE g."LemmaKey" = @LemmaKey
                            """;
        using var connection = await _factory.CreateDbConnectionAsync(token);
        var row = await connection.QuerySingleOrDefaultAsync<GroupRow>(new CommandDefinition(sql, new { LemmaKey = lemmaKey }, cancellationToken: token));
        return row?.ToInfo();
    }

    public async Task<IReadOnlyList<LemmaFormInfo>> GetFormsAsync(int groupId, CancellationToken token = default)
    {
        const string sql = """
                           SELECT f."ParadigmGroup"
                                , f."Code"
                                , f."Strongs"
                                , f."Corpus"
                                , f."Status"
                                , f."Tense"
                                , f."Voice"
                                , f."Mood"
                                , f."Person"
                                , f."Number"
                                , f."Gender"
                                , f."Case"
                                , f."Degree"
                                , f."Stem"
                                , f."HebrewForm"
                                , f."State"
                                , f."Suffix"
                                , f."Form"
                                , f."FormKey"
                                , array_to_string(f."Spellings", E'\u001F') AS "Spellings"
                                , f."Occurrences"
                           FROM "unshackled-word"."LemmaForms" f
                           WHERE f."GroupId" = @GroupId
                           ORDER BY f."Code", f."FormKey", f."Suffix" NULLS FIRST, f."Strongs", f."Corpus", f."Status"
                           """;
        using var connection = await _factory.CreateDbConnectionAsync(token);
        var rows = await connection.QueryAsync<FormRow>(new CommandDefinition(sql, new { GroupId = groupId }, cancellationToken: token));
        return [.. rows.Select(r => r.ToInfo())];
    }

    public async Task<IReadOnlyList<string>> FindLemmaKeysByStrongsAsync(string strongs, CancellationToken token = default)
    {
        const string sql = """
                           SELECT g."LemmaKey"
                           FROM "unshackled-word"."LemmaFormGroups" g
                           WHERE 1=1
                               AND (g."BaseStrongs" = @Strongs OR @Strongs = ANY (g."Variants"))
                           ORDER BY g."LemmaKey"
                           """;
        using var connection = await _factory.CreateDbConnectionAsync(token);

        return [.. await connection.QueryAsync<string>(new CommandDefinition(sql, new { Strongs = strongs }, cancellationToken: token))];
    }

    public async Task<IReadOnlyList<FormGlossInfo>> GetGlossesAsync(string lemmaKey, bool includeProposed, CancellationToken token = default)
    {
        const string sql = """
                           SELECT g."Code"
                                , g."Suffix"
                                , g."Gloss"
                                , g."Status"
                           FROM "unshackled-word"."LemmaFormGlosses" g
                           WHERE 1=1
                               AND g."LemmaKey" = @LemmaKey
                               AND (g."Status" = 'confirmed' OR (@IncludeProposed AND g."Status" = 'proposed'))
                           """;
        using var connection = await _factory.CreateDbConnectionAsync(token);
        var rows = await connection.QueryAsync<FormGlossInfo>(new CommandDefinition(sql, new { LemmaKey = lemmaKey, IncludeProposed = includeProposed }, cancellationToken: token));

        return [.. rows];
    }

    public async Task<IReadOnlyList<string>> GetGreekSurfacesAsync(IReadOnlyList<string> strongs, string code, CancellationToken token = default)
    {
        const string sql = """
                           SELECT DISTINCT w."Greek"
                           FROM "unshackled-word"."StepGreekWords" w
                           WHERE 1=1
                               AND w."DisambiguatedStrongs" = ANY(@Strongs)
                               AND w."Morphology" = @Code
                               AND w."LxxRefId" >= @FirstNtRefId
                           """;
        using var connection = await _factory.CreateDbConnectionAsync(token);
        var rows = await connection.QueryAsync<string>(new CommandDefinition(sql, new { Strongs = strongs.ToArray(), Code = code, FirstNtRefId = GrammarFormsRepository.FirstNtRefId }, cancellationToken: token));
        return [.. rows];
    }

    public async Task<IReadOnlyList<string>> GetLxxSurfacesAsync(IReadOnlyList<string> strongs, string code, string? status, CancellationToken token = default)
    {
        const string sql = """
                           SELECT DISTINCT w."Greek"
                           FROM "unshackled-word"."LxxWordTags" t
                               JOIN "unshackled-word"."LxxWords" w ON w."Id" = t."LxxWordId"
                           WHERE 1=1
                               AND t."Strongs" = ANY(@Strongs)
                               AND t."Morphology" = @Code
                               AND (@Status::text IS NULL OR t."Status" = @Status)
                           """;
        using var connection = await _factory.CreateDbConnectionAsync(token);
        var rows = await connection.QueryAsync<string>(new CommandDefinition(sql, new { Strongs = strongs.ToArray(), Code = code, Status = status }, cancellationToken: token));
        return [.. rows];
    }

    public async Task<IReadOnlyList<HebrewWordSurface>> GetHebrewSurfacesAsync(IReadOnlyList<string> strongs, CancellationToken token = default)
    {
        const string sql = """
                           SELECT DISTINCT w."Grammar"          AS "Grammar"
                                         , w."HebrewNormalised" AS "HebrewNormalised"
                           FROM "unshackled-word"."StepHebrewWords" w
                           WHERE 1=1
                               AND split_part(w."RootDisambiguatedStrongsInstance", '_', 1) = ANY(@Strongs)
                               AND w."Grammar" <> ''
                           """;
        using var connection = await _factory.CreateDbConnectionAsync(token);
        var rows = await connection.QueryAsync<HebrewWordSurface>(new CommandDefinition(sql, new { Strongs = strongs.ToArray() }, cancellationToken: token));
        return [.. rows];
    }

    private static string[] Split(string joined) => joined.Length == 0 ? [] : joined.Split(ArraySeparator);

    private sealed record GroupRow(int Id, string Language, string LemmaKey, string BaseStrongs, string Lemma, string LemmaNoDiacritics, string Transliteration,
        string Gloss, string? GlossDe, string PartOfSpeech, string Variants, int CountNt, int CountOt, int CountLxxConfirmed, int CountLxxProposed)
    {
        public LemmaGroupInfo ToInfo() => new(Id, Language, LemmaKey, BaseStrongs, Lemma, LemmaNoDiacritics, Transliteration, Gloss, GlossDe, PartOfSpeech,
            Split(Variants), CountNt, CountOt, CountLxxConfirmed, CountLxxProposed);
    }

    private sealed record FormRow(string ParadigmGroup, string Code, string Strongs, string Corpus, string Status, string? Tense, string? Voice, string? Mood,
        string? Person, string? Number, string? Gender, string? Case, string? Degree, string? Stem, string? HebrewForm, string? State, string? Suffix, string Form,
        string FormKey, string Spellings, int Occurrences)
    {
        public LemmaFormInfo ToInfo() => new(ParadigmGroup, Code, Strongs, Corpus, Status, Tense, Voice, Mood, Person, Number, Gender, Case, Degree, Stem, HebrewForm,
            State, Suffix, Form, FormKey, Split(Spellings), Occurrences);
    }
}
