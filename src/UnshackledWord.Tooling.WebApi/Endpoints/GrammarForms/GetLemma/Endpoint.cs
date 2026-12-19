using System.Text;
using FastEndpoints;
using UnshackledWord.Application.Features.GrammarForms;
using UnshackledWord.Application.Features.GrammarForms.Layout;
using UnshackledWord.Domain.WebApi.GrammarForms;
using UnshackledWord.Tooling.WebApi.Auth;
using UnshackledWord.Tooling.WebApi.RateLimiting;

namespace UnshackledWord.Tooling.WebApi.Endpoints.GrammarForms.GetLemma;

/// <summary>Public read of one lemma group with its rows grouped by paradigm family (roadmap 0037.2; the table layout follows in 0037.3).</summary>
[RateLimitGroup(RateLimitGroups.Search)]
public sealed class Endpoint : Endpoint<GetGrammarLemmaRequest, GetGrammarLemmaResponse>
{
    private readonly ILemmaFormsReadRepository _repository;
    private readonly IGrammarFormAdditionRepository _additions;

    public Endpoint(ILemmaFormsReadRepository repository, IGrammarFormAdditionRepository additions)
    {
        _repository = repository;
        _additions = additions;
    }

    public override void Configure()
    {
        Get("lemmas/{lemmaKey}");
        Group<RouteGroupConfig>();
        AllowAnonymous();
        Summary(s => s.Summary = "One lemma group (lemmaKey like 'G3089 λύω', URL-encoded) with its LemmaForms rows grouped by paradigm family in a fixed order. Admin/Maintainer also get proposed glosses and proposed added forms (`corpus = added`, `status = proposed`) with `private, no-store`; everyone else only confirmed ones, cached publicly for 5 minutes. 404 for an unknown key.");
    }

    public override async Task HandleAsync(GetGrammarLemmaRequest req, CancellationToken ct)
    {
        var group = await _repository.FindGroupAsync(req.LemmaKey.Normalize(NormalizationForm.FormC).Trim(), ct);
        if (group is null)
        {
            await Send.NotFoundAsync(ct);

            return;
        }

        // Proposed glosses and proposed added forms are for maintainers only, so their answer is never cached by a shared cache
        var includeProposed = User.HasWriteRole();
        HttpContext.Response.Headers.CacheControl = includeProposed ? "private, no-store" : "public, max-age=300";
        HttpContext.Response.Headers.Vary = "Authorization, Cookie";
        var forms = await _repository.GetFormsAsync(group.Id, ct);
        var glosses = await _repository.GetGlossesAsync(group.LemmaKey, includeProposed, ct);
        if (includeProposed)
        {
            forms = WithProposed(group, forms, await _additions.ListAsync(group.LemmaKey, ct));
        }

        await Send.OkAsync(Build(group, forms, glosses), ct);
    }

    /// <summary>
    /// The stored rows plus the group's proposed additions (roadmap 0037.10; proposals are not in <c>LemmaForms</c>). Maintainer answers only: never call it for an
    /// answer that may be cached publicly.
    /// </summary>
    internal static IReadOnlyList<LemmaFormInfo> WithProposed(LemmaGroupInfo group, IReadOnlyList<LemmaFormInfo> forms, IReadOnlyList<GrammarFormAddition> additions)
    {
        var proposed = GrammarFormAdditionRules.ProposedFormInfos(additions, group.Language, forms);

        return proposed.Count == 0 ? forms : [.. forms, .. proposed];
    }

    /// <summary>The answer for one group and its rows; also the answer of the maintainer additions endpoints (0037.6b), so the page re-renders without a second call.</summary>
    internal static GetGrammarLemmaResponse Build(LemmaGroupInfo group, IReadOnlyList<LemmaFormInfo> forms, IReadOnlyList<FormGlossInfo>? glosses = null)
    {
        var glossByKey = (glosses ?? []).ToDictionary(g => (g.Code, g.Suffix));
        var byGroup = forms.ToLookup(f => f.ParadigmGroup);

        return new GetGrammarLemmaResponse
        {
            Group = new GrammarLemmaGroupResponse
            {
                LemmaKey = group.LemmaKey,
                Language = group.Language,
                BaseStrongs = group.BaseStrongs,
                Variants = [.. group.Variants],
                Lemma = group.Lemma,
                Transliteration = group.Transliteration,
                Gloss = string.IsNullOrWhiteSpace(group.GlossDe) ? group.Gloss : group.GlossDe,
                GlossLanguage = string.IsNullOrWhiteSpace(group.GlossDe) ? "en" : "de",
                PartOfSpeech = group.PartOfSpeech,
                CountNt = group.CountNt,
                CountOt = group.CountOt,
                CountLxxConfirmed = group.CountLxxConfirmed,
                CountLxxProposed = group.CountLxxProposed,
            },
            ParadigmGroups = [.. ParadigmGroup.All.Where(p => byGroup.Contains(p)).Select(p => new GrammarParadigmGroupResponse
            {
                ParadigmGroup = p,
                Rows = [.. byGroup[p].Select(ToRow)],
            })],
            Sections = [.. ParadigmLayoutBuilder.Build(forms, group.PartOfSpeech).Select(sec => ToSection(sec, glossByKey))],
        };
    }

    private static GrammarSectionResponse ToSection(ParadigmSection s, Dictionary<(string Code, string Suffix), FormGlossInfo> glosses) => new()
    {
        Id = s.Id,
        TitleKey = s.TitleKey,
        Tables = [.. s.Tables.Select(t => new GrammarTableResponse
        {
            Id = t.Id,
            TitleKeys = [.. t.TitleKeys],
            Deponent = t.Deponent,
            Columns = [.. t.Columns.Select(c => new GrammarColumnResponse { Key = c.Key, LabelKey = c.LabelKey })],
            Rows = [.. t.Rows.Select(r => new GrammarTableRowResponse
            {
                RowKey = r.RowKey,
                LabelKeys = [.. r.LabelKeys],
                Cells = [.. r.Cells.Select(c => new GrammarCellResponse
                {
                    ColumnKey = c.ColumnKey,
                    Forms = [.. c.Forms.Select(f =>
                    {
                        glosses.TryGetValue((f.Code, f.Suffix ?? string.Empty), out var gloss);

                        return new GrammarCellFormResponse
                        {
                            Code = f.Code, Form = f.Form, FormKey = f.FormKey, Spellings = [.. f.Spellings], Occurrences = f.Occurrences, Corpus = f.Corpus, Status = f.Status,
                            State = f.State, Suffix = f.Suffix, Strongs = f.Strongs, Gloss = gloss?.Gloss, GlossStatus = gloss?.Status
                        };
                    })],
                })],
            })],
        })],
    };

    internal static GrammarFormRowResponse ToRow(LemmaFormInfo f) => new()
    {
        Code = f.Code,
        Strongs = f.Strongs,
        ParadigmGroup = f.ParadigmGroup,
        Keys = new GrammarFormKeysResponse
        {
            Tense = f.Tense, Voice = f.Voice, Mood = f.Mood, Person = f.Person, Number = f.Number, Gender = f.Gender, Case = f.Case,
            Degree = f.Degree, Stem = f.Stem, HebrewForm = f.HebrewForm, State = f.State, Suffix = f.Suffix,
        },
        Form = f.Form,
        FormKey = f.FormKey,
        Spellings = [.. f.Spellings],
        Occurrences = f.Occurrences,
        Corpus = f.Corpus,
        Status = f.Status,
    };
}
