using Dapper;
using UnshackledWord.Application.Features.GrammarForms;
using UnshackledWord.Application.Features.GrammarForms.Glosses;
using UnshackledWord.Domain.WebApi.Maintainer;

namespace UnshackledWord.Infrastructure.GrammarForms;

/// <summary>Review list of the added forms (roadmap 0037.10): paged, with the decoded label of the code and whether the form has become attested.</summary>
public sealed partial class GrammarFormAdditionRepository
{
    private const int ReviewPageSize = 50;

    private const string SelectReview = $"""
        SELECT {GrammarFormAdditionStore.SelectColumns}
             , COALESCE(g."Language", '') AS "Language"
             , COALESCE(g."Lemma", '') AS "Lemma"
             , COALESCE(g."PartOfSpeech", '') AS "PartOfSpeech"
             , COALESCE((
                   SELECT sum(f."Occurrences")
                   FROM "unshackled-word"."LemmaForms" f
                   WHERE 1=1
                       AND f."GroupId" = g."Id"
                       AND f."Corpus" <> 'added'
                       AND f."Status" = 'confirmed'
                       AND f."Code" = a."Code"
                       AND f."FormKey" = a."FormKey"
                       AND f."Suffix" IS NOT DISTINCT FROM NULLIF(a."Suffix", '')
               ), 0)::int4 AS "Attested"
        FROM "unshackled-word"."LemmaFormAdditions" a
            LEFT JOIN "unshackled-word"."LemmaFormGroups" g ON g."LemmaKey" = a."LemmaKey"
        WHERE 1=1
            AND (@Lemma::text IS NULL OR strpos(lower(a."LemmaKey"), lower(@Lemma)) > 0)
            AND (@Status::text IS NULL OR a."Status" = @Status)
        ORDER BY a."LemmaKey" COLLATE "C"
               , a."Code" COLLATE "C"
               , a."Suffix"
               , a."FormKey"
        LIMIT @Take OFFSET @Skip
        """;

    private const string CountReview = """
        SELECT a."Status"
             , count(*)::int4 AS "Count"
        FROM "unshackled-word"."LemmaFormAdditions" a
        WHERE 1=1
            AND (@Lemma::text IS NULL OR strpos(lower(a."LemmaKey"), lower(@Lemma)) > 0)
        GROUP BY a."Status"
        """;

    /// <summary>One page of the review list; <paramref name="status"/> null = every status; <paramref name="unpaged"/> returns every matching row (the caller filters and pages, e.g. by table).</summary>
    public async Task<GrammarFormAdditionReviewListResponse> ListReviewAsync(string? lemma, string? status, int page, CancellationToken token = default, bool unpaged = false)
    {
        page = Math.Max(page, 1);
        lemma = string.IsNullOrWhiteSpace(lemma) ? null : lemma.Trim();
        using var connection = await _factory.CreateDbConnectionAsync(token);
        var rows = (await connection.QueryAsync<ReviewRow>(new CommandDefinition(SelectReview, new
        {
            Lemma = lemma,
            Status = status,
            Take = unpaged ? int.MaxValue : ReviewPageSize,
            Skip = unpaged ? 0 : (page - 1) * ReviewPageSize,
        }, cancellationToken: token))).ToList();
        var counts = (await connection.QueryAsync<StatusCount>(new CommandDefinition(CountReview, new { Lemma = lemma }, cancellationToken: token)))
            .ToDictionary(c => c.Status, c => c.Count);
        var proposed = counts.GetValueOrDefault(GrammarFormAdditionStatus.Proposed);
        var confirmed = counts.GetValueOrDefault(GrammarFormAdditionStatus.Confirmed);
        var rejected = counts.GetValueOrDefault(GrammarFormAdditionStatus.Rejected);

        return new GrammarFormAdditionReviewListResponse
        {
            Page = page,
            PageSize = ReviewPageSize,
            Total = status is null ? proposed + confirmed + rejected : counts.GetValueOrDefault(status),
            Proposed = proposed,
            Confirmed = confirmed,
            Rejected = rejected,
            Rows = [.. rows.Select(r => r.ToResponse())],
        };
    }

    private sealed class StatusCount
    {
        public string Status { get; init; } = string.Empty;
        public int Count { get; init; }
    }

    private sealed class ReviewRow
    {
        public int Id { get; set; }
        public string LemmaKey { get; set; } = string.Empty;
        public string Strongs { get; set; } = string.Empty;
        public string Code { get; set; } = string.Empty;
        public string Suffix { get; set; } = string.Empty;
        public string Form { get; set; } = string.Empty;
        public string FormKey { get; set; } = string.Empty;
        public string Source { get; set; } = string.Empty;
        public int? UserId { get; set; }
        public DateTime CreatedAt { get; set; }
        public DateTime UpdatedAt { get; set; }
        public string Status { get; set; } = string.Empty;
        public string Origin { get; set; } = string.Empty;
        public int? AgentRunId { get; set; }
        public string Language { get; set; } = string.Empty;
        public string Lemma { get; set; } = string.Empty;
        public string PartOfSpeech { get; set; } = string.Empty;
        public int Attested { get; set; }

        public GrammarFormAdditionReviewRow ToResponse()
        {
            var addition = new GrammarFormAddition(Id, LemmaKey, Strongs, Code, Suffix, Form, FormKey, Source, UserId,
                new DateTimeOffset(DateTime.SpecifyKind(CreatedAt, DateTimeKind.Utc)), new DateTimeOffset(DateTime.SpecifyKind(UpdatedAt, DateTimeKind.Utc)), Status, Origin,
                AgentRunId);
            var row = Language.Length == 0 ? null : GrammarFormAdditionRules.ToRow(addition, Language);

            return new GrammarFormAdditionReviewRow
            {
                Addition = GrammarFormAdditionResponses.From(addition),
                Lemma = Lemma,
                Label = row is null
                    ? string.Empty
                    : FormGlossLabel.For(new FormGlossCandidateRow
                    {
                        Language = Language,
                        PartOfSpeech = PartOfSpeech,
                        Code = Code,
                        Suffix = Suffix,
                        Tense = row.Keys.Tense,
                        Voice = row.Keys.Voice,
                        Mood = row.Keys.Mood,
                        Person = row.Keys.Person,
                        Number = row.Keys.Number,
                        Gender = row.Keys.Gender,
                        Case = row.Keys.Case,
                        Degree = row.Keys.Degree,
                        Stem = row.Keys.Stem,
                        HebrewForm = row.Keys.HebrewForm,
                        State = row.Keys.State,
                        Form = Form,
                    }),
                Attested = Attested,
            };
        }
    }
}

/// <summary>Maps a stored addition to its API answer (maintainer additions endpoints and review list).</summary>
public static class GrammarFormAdditionResponses
{
    public static GrammarFormAdditionResponse From(GrammarFormAddition a) => new()
    {
        Id = a.Id,
        LemmaKey = a.LemmaKey,
        Strongs = a.Strongs,
        Code = a.Code,
        Suffix = a.Suffix.Length == 0 ? null : a.Suffix,
        Form = a.Form,
        FormKey = a.FormKey,
        Source = a.Source,
        Status = a.Status,
        Origin = a.Origin,
        UpdatedAt = a.UpdatedAt,
    };
}
