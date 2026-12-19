using Dapper;
using UnshackledWord.Application.Features.GrammarForms.Glosses;
using UnshackledWord.Domain.WebApi.Maintainer;

namespace UnshackledWord.Infrastructure.GrammarForms.Glosses;

/// <summary>Review list of the glosses (roadmap 0037.7f): paged list with decoded labels, and confirm / edit / reject of one gloss.</summary>
public sealed partial class FormGlossRepository
{
    private const int PageSize = 50;

    // The gloss rows with the group (lemma, language) and the most frequent spelling of the code, whose decoded columns give the label.
    private const string SelectReview = """
        SELECT x."LemmaKey"
             , COALESCE(g."Lemma", '') AS "Lemma"
             , COALESCE(g."Language", '') AS "Language"
             , COALESCE(g."PartOfSpeech", '') AS "PartOfSpeech"
             , x."Code"
             , x."Suffix"
             , x."Gloss"
             , x."Status"
             , x."Source"
             , x."UpdatedAt"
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
             , COALESCE(f."Form", '') AS "Form"
        FROM "unshackled-word"."LemmaFormGlosses" x
            LEFT JOIN "unshackled-word"."LemmaFormGroups" g ON g."LemmaKey" = x."LemmaKey"
            LEFT JOIN LATERAL
            (
                SELECT lf.*
                FROM "unshackled-word"."LemmaForms" lf
                WHERE 1=1
                    AND lf."GroupId" = g."Id"
                    AND lf."Code" = x."Code"
                    AND COALESCE(lf."Suffix", '') = x."Suffix"
                ORDER BY (lf."Status" = 'confirmed') DESC
                       , lf."Occurrences" DESC
                LIMIT 1
            ) f ON true
        WHERE 1=1
            AND (@Lemma::text IS NULL OR strpos(lower(x."LemmaKey"), lower(@Lemma)) > 0)
            AND (@Status::text IS NULL OR x."Status" = @Status)
        ORDER BY x."LemmaKey" COLLATE "C"
               , x."Code" COLLATE "C"
               , x."Suffix"
        LIMIT @Take OFFSET @Skip
        """;

    private const string CountReview = """
        SELECT x."Status"
             , count(*)::int4 AS "Count"
        FROM "unshackled-word"."LemmaFormGlosses" x
        WHERE 1=1
            AND (@Lemma::text IS NULL OR strpos(lower(x."LemmaKey"), lower(@Lemma)) > 0)
        GROUP BY x."Status"
        """;

    // confirm keeps text and source; edit replaces the text and makes it a human gloss; reject keeps the text (the next run does not ask the code again).
    private const string ReviewUpdate = """
        UPDATE "unshackled-word"."LemmaFormGlosses"
        SET "Gloss"     = COALESCE(@Gloss, "Gloss")
          , "Status"    = @Status
          , "Source"    = COALESCE(@Source, "Source")
          , "UserId"    = @UserId
          , "UpdatedAt" = now()
        WHERE 1=1
            AND "LemmaKey" = @LemmaKey
            AND "Code" = @Code
            AND "Suffix" = @Suffix
        RETURNING "Gloss", "Status", "Source", "UpdatedAt"
        """;

    /// <summary>One page of the review list; <paramref name="status"/> null = every status.</summary>
    public async Task<FormGlossListResponse> ListAsync(string? lemma, string? status, int page, CancellationToken token = default)
    {
        page = Math.Max(page, 1);
        lemma = string.IsNullOrWhiteSpace(lemma) ? null : lemma.Trim();
        using var connection = await _connectionFactory.CreateDbConnectionAsync(token);
        var rows = (await connection.QueryAsync<ReviewRow>(new CommandDefinition(SelectReview, new
        {
            Lemma = lemma,
            Status = status,
            Take = PageSize,
            Skip = (page - 1) * PageSize,
        }, cancellationToken: token))).ToList();
        var counts = (await connection.QueryAsync<StatusCount>(new CommandDefinition(CountReview, new { Lemma = lemma }, cancellationToken: token)))
            .ToDictionary(c => c.Status, c => c.Count);
        var proposed = counts.GetValueOrDefault(FormGlossStatus.Proposed);
        var confirmed = counts.GetValueOrDefault(FormGlossStatus.Confirmed);
        var rejected = counts.GetValueOrDefault(FormGlossStatus.Rejected);

        return new FormGlossListResponse
        {
            Page = page,
            PageSize = PageSize,
            Total = status is null ? proposed + confirmed + rejected : counts.GetValueOrDefault(status),
            Proposed = proposed,
            Confirmed = confirmed,
            Rejected = rejected,
            Rows = [.. rows.Select(r => r.ToResponse())],
        };
    }

    /// <summary>Sets status (and for an edit text and source) of one gloss; null when the row does not exist. The text is checked by the caller.</summary>
    public async Task<ReviewFormGlossResponse?> ReviewAsync(string lemmaKey, string code, string suffix, string status, string? gloss, string? source, int userId, CancellationToken token = default)
    {
        using var connection = await _connectionFactory.CreateDbConnectionAsync(token);

        return await connection.QuerySingleOrDefaultAsync<ReviewFormGlossResponse>(new CommandDefinition(ReviewUpdate, new
        {
            LemmaKey = lemmaKey,
            Code = code,
            Suffix = suffix,
            Status = status,
            Gloss = gloss,
            Source = source,
            UserId = userId,
        }, cancellationToken: token));
    }

    private sealed class StatusCount
    {
        public string Status { get; init; } = string.Empty;
        public int Count { get; init; }
    }

    private sealed class ReviewRow
    {
        public string LemmaKey { get; init; } = string.Empty;
        public string Lemma { get; init; } = string.Empty;
        public string Language { get; init; } = string.Empty;
        public string PartOfSpeech { get; init; } = string.Empty;
        public string Code { get; init; } = string.Empty;
        public string Suffix { get; init; } = string.Empty;
        public string Gloss { get; init; } = string.Empty;
        public string Status { get; init; } = string.Empty;
        public string Source { get; init; } = string.Empty;
        public DateTimeOffset UpdatedAt { get; init; }
        public string? Tense { get; init; }
        public string? Voice { get; init; }
        public string? Mood { get; init; }
        public string? Person { get; init; }
        public string? Number { get; init; }
        public string? Gender { get; init; }
        public string? Case { get; init; }
        public string? Degree { get; init; }
        public string? Stem { get; init; }
        public string? HebrewForm { get; init; }
        public string? State { get; init; }
        public string Form { get; init; } = string.Empty;

        public FormGlossReviewRow ToResponse() => new()
        {
            LemmaKey = LemmaKey,
            Lemma = Lemma,
            Code = Code,
            Suffix = Suffix,
            Label = Language.Length == 0
                ? string.Empty
                : FormGlossLabel.For(new FormGlossCandidateRow
                {
                    Language = Language,
                    PartOfSpeech = PartOfSpeech,
                    Code = Code,
                    Suffix = Suffix,
                    Tense = Tense,
                    Voice = Voice,
                    Mood = Mood,
                    Person = Person,
                    Number = Number,
                    Gender = Gender,
                    Case = Case,
                    Degree = Degree,
                    Stem = Stem,
                    HebrewForm = HebrewForm,
                    State = State,
                    Form = Form,
                }),
            Example = Form,
            Gloss = Gloss,
            Status = Status,
            Source = Source,
            UpdatedAt = UpdatedAt,
        };
    }
}
