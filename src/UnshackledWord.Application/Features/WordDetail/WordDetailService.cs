using System.Globalization;
using UnshackledWord.Application.Features.CrossReferences;
using UnshackledWord.Application.Features.PlaceLocations;
using UnshackledWord.Application.Features.ScriptureReferences;
using UnshackledWord.Application.Features.VerseCounting;
using UnshackledWord.Application.Repositories;
using UnshackledWord.Domain.Models.BibleStructure;
using UnshackledWord.Domain.Models.BibleStructure.References;
using UnshackledWord.Domain.Models.Grammar;
using UnshackledWord.Domain.Models.Study;
using UnshackledWord.Domain.WebApi.Elberfelder.GetWordDetail;
using UnshackledWord.Domain.WebApi.PlaceLocations;

namespace UnshackledWord.Application.Features.WordDetail;

public sealed class WordDetailService : IWordDetailService
{
    private const int LastHebrewBookId = 39;
    private const int ManyOriginalsThreshold = 3;
    private const int MaxRenderings = 5;
    private const int MaxCrossReferences = 20;
    private const int MaxCrossReferenceRows = 500;
    private const string NamedPlaceKind = "place";

    private readonly IWordDetailRepository _words;
    private readonly IHebrewMorphemeRepository _morphemes;
    private readonly IStrongsLexiconRepository _lexicon;
    private readonly ITskRepository _tsk;
    private readonly IVerseCountingMapProvider _countingMap;
    private readonly IGeoPlaceRepository _places;

    public WordDetailService(IWordDetailRepository words, IHebrewMorphemeRepository morphemes, IStrongsLexiconRepository lexicon, ITskRepository tsk, IVerseCountingMapProvider countingMap, IGeoPlaceRepository places)
    {
        _places = places;
        _countingMap = countingMap;
        _words = words;
        _morphemes = morphemes;
        _lexicon = lexicon;
        _tsk = tsk;
    }

    public async Task<GetWordDetailResponse?> GetAsync(int wordId, CancellationToken token = default)
    {
        var word = await _words.GetWordAsync(wordId, token);
        if (word is null)
        {
            return null;
        }

        var isHebrew = word.BibleBookId <= LastHebrewBookId;
        IReadOnlyList<ReadingRowBase> rows = isHebrew
            ? await _words.GetHebrewReadingsAsync(wordId, token)
            : await _words.GetGreekReadingsAsync(wordId, token);

        IReadOnlyList<CoMappedWordRow> coRows = rows.Count == 0 ? [] : await _words.GetCoMappedWordsAsync(wordId, isHebrew, token);

        // The schema has no user/model/confirmation columns yet, so every legacy mapping is reported as an AI mapping.
        return await BuildAsync(word, rows, coRows, "ai", token);
    }

    public async Task<GetWordDetailResponse> BuildAsync(ElbWordRow word, IReadOnlyList<ReadingRowBase> rows, IReadOnlyList<CoMappedWordRow> coRows, string mappingSource, CancellationToken token = default)
    {
        var isHebrew = word.BibleBookId <= LastHebrewBookId;
        var map = await _countingMap.GetAsync(token);

        var readingRows = rows
            .Where(r => r.StepWordId is not null && !string.IsNullOrEmpty(r.Original))
            .OrderBy(r => r.PositionInVerse ?? int.MaxValue)
            .ThenBy(r => r.StepWordId)
            .ToList();

        var morphemesByWord = new Dictionary<int, List<HebrewMorpheme>>();
        if (isHebrew && readingRows.Count > 0)
        {
            var ids = readingRows.Select(r => r.StepWordId!.Value).Distinct().ToArray();
            foreach (var group in (await _morphemes.GetByStepWordIdsAsync(ids, token)).GroupBy(m => m.StepHebrewWordsId))
            {
                morphemesByWord[group.Key] = group.OrderBy(m => m.PositionInWord).ToList();
            }
        }

        // One query for all Greek readings (also the revision path, which builds through here).
        var editionsByWord = new Dictionary<int, List<GreekWordEditionRow>>();
        IReadOnlyList<GreekEditionRow> mainEditions = [];
        if (!isHebrew && readingRows.Count > 0)
        {
            var ids = readingRows.Select(r => r.StepWordId!.Value).Distinct().ToArray();
            mainEditions = await _words.GetMainGreekEditionsAsync(token);
            foreach (var group in (await _words.GetGreekWordEditionsAsync(ids, token)).GroupBy(e => e.StepWordId))
            {
                editionsByWord[group.Key] = group.ToList();
            }
        }

        var lexiconCache = new Dictionary<string, LexiconEntry?>();
        var statsCache = new Dictionary<string, (int Count, List<RenderingResponse> Renderings)>();
        var entityCache = new Dictionary<string, NamedEntityResponse?>();
        var readings = new List<OriginalReadingResponse>();
        foreach (var row in readingRows)
        {
            var strongs = CleanStrongs(row.Strongs);
            if (!lexiconCache.TryGetValue(strongs, out var entry))
            {
                entry = await LexiconSummaries.FindEntryAsync(_lexicon, strongs, token);
                lexiconCache[strongs] = entry;
            }

            if (!statsCache.TryGetValue(strongs, out var stats))
            {
                stats = await GetStrongsStatsAsync(strongs, isHebrew, token);
                statsCache[strongs] = stats;
            }

            if (!entityCache.TryGetValue(strongs, out var entity))
            {
                entity = await FindNamedEntityAsync(strongs, word.HebRefId, token);
                entityCache[strongs] = entity;
            }

            var reading = BuildReading(word, row, strongs, entry, morphemesByWord, coRows, map);
            reading.Entity = entity;
            if (!isHebrew)
            {
                // A word without any edition row (not imported yet) is not reported as "missing everywhere".
                if (editionsByWord.TryGetValue(row.StepWordId!.Value, out var editionRows))
                {
                    reading.Editions = ReadingEditionsBuilder.Build(editionRows, mainEditions);
                }
            }

            if (stats.Count > 0)
            {
                reading.OccurrenceCount = stats.Count;
            }

            if (stats.Renderings.Count > 0)
            {
                reading.Renderings = stats.Renderings;
            }

            readings.Add(reading);
        }

        var response = new GetWordDetailResponse
        {
            WordId = word.Id,
            WordInContext = word.WordInContext,
            PositionInVerse = word.PositionInVerse,
            GermanLemma = NullIfEmpty(word.GermanLemma),
            IsAddedWord = rows.Count > 0 && rows.All(r => r.IsAddedWord == true && r.StepWordId is null) ? true : null,
            Readings = readings,
        };

        if (rows.Count > 0)
        {
            response.Mapping = new MappingProvenanceResponse
            {
                Source = mappingSource,
                CreatedAt = FormatTimestamp(rows.Max(r => r.MappingCreatedAt)),
            };
        }

        var coMapped = BuildCoMappedWords(coRows);
        if (coMapped.Count > 0)
        {
            response.CoMappedWords = coMapped;
        }

        var hints = new List<string>();
        if (readings.Count >= ManyOriginalsThreshold)
        {
            hints.Add("manyOriginals");
        }

        if (rows.Any(r => r.GermanWordPart?.Trim() == "*"))
        {
            hints.Add("unclearWordPart");
        }

        if (!isHebrew && word.HebRefId > 0 && await _words.HasTextVariantsAsync(word.HebRefId, token))
        {
            hints.Add("textVariants");
        }

        if (hints.Count > 0)
        {
            response.Hints = hints;
        }

        if (word.HebRefId > 0)
        {
            // All rows of the verse (the busiest has ~110): hidden links are dropped and highlighted ones move first before the list is cut (roadmap 0024.3).
            // Links attached to this word (roadmap 0024.5, state ok, the word's position inside the link's range) come first, the rest keep the
            // curated order (the sort is stable).
            var tsk = CrossReferenceCuration.Arrange(await _tsk.GetOutgoingAsync(word.HebRefId, word.HebRefId, MaxCrossReferenceRows, token))
                .Select(CrossReferenceMapper.Build)
                .OrderBy(r => CrossReferenceWordLink.IsOnWord(r.Word, word.PositionInVerse) ? 0 : 1)
                .ToList();
            var crossReferences = tsk.Take(MaxCrossReferences).ToList();
            if (crossReferences.Count > 0)
            {
                response.CrossReferences = crossReferences;
                if (tsk.Count > MaxCrossReferences)
                {
                    response.CrossReferencesTruncated = true;
                }
            }
        }

        return response;
    }

    private static OriginalReadingResponse BuildReading(
        ElbWordRow word,
        ReadingRowBase row,
        string strongs,
        LexiconEntry? entry,
        Dictionary<int, List<HebrewMorpheme>> morphemesByWord,
        IReadOnlyList<CoMappedWordRow> coRows,
        IVerseCountingMap map)
    {
        var stepWordId = row.StepWordId!.Value;
        var reading = new OriginalReadingResponse
        {
            StepWordId = stepWordId,
            PositionInVerse = row.PositionInVerse ?? 0,
            GermanWordPart = CleanWordPart(row.GermanWordPart, word.WordInContext),
            Original = row.Original!,
            Transliteration = NullIfEmpty(row.Transliteration),
            Strongs = strongs,
            ContextGloss = NullIfEmpty(row.ContextGloss),
            Lexicon = LexiconSummaries.Build(strongs, entry, map),
        };

        var shared = coRows
            .Where(c => c.Relation == CoMappedRelations.SameOriginal && c.StepWordId == stepWordId)
            .OrderBy(c => c.PositionInVerse)
            .Select(c => c.WordId)
            .Distinct()
            .ToList();
        if (shared.Count > 0)
        {
            reading.SharedWithWordIds = shared;
        }

        switch (row)
        {
            case GreekReadingRow greek:
                reading.Language = "greek";
                reading.Lemma = NullIfEmpty(greek.Lemma) ?? entry?.OriginalWord;
                reading.Gloss = NullIfEmpty(greek.Gloss) ?? NullIfEmpty(entry?.Gloss);
                reading.Morphology = BuildGreekMorphology(greek);
                break;
            case HebrewReadingRow hebrew:
                var decoded = HebrewMorphologyDecoder.Decode(hebrew.MorphologyCode);
                reading.Language = decoded.IsAramaic ? "aramaic" : "hebrew";
                reading.Lemma = NullIfEmpty(entry?.OriginalWord);
                reading.Gloss = NullIfEmpty(entry?.Gloss);
                if (!string.IsNullOrWhiteSpace(hebrew.MorphologyCode))
                {
                    reading.Morphology = ToResponse(hebrew.MorphologyCode.Trim(), decoded.Root, null);
                }

                if (morphemesByWord.TryGetValue(stepWordId, out var morphemes) && morphemes.Count > 0)
                {
                    reading.Morphemes = BuildMorphemes(morphemes, decoded);
                }

                break;
        }

        return reading;
    }

    private static MorphologyResponse? BuildGreekMorphology(GreekReadingRow row)
    {
        if (string.IsNullOrWhiteSpace(row.MorphologyCode))
        {
            return null;
        }

        var keys = GreekMorphologyDecoder.Decode(row.MorphologyCode);
        string? description = null;
        if (keys.PartOfSpeech is null)
        {
            var parts = new[]
            {
                row.StepPartOfSpeech, row.StepTense, row.StepVoice, row.StepMood,
                row.StepPerson, row.StepCase, row.StepNumber, row.StepGender
            }.Where(p => !string.IsNullOrWhiteSpace(p)).ToList();
            description = parts.Count > 0 ? string.Join(", ", parts) : null;
        }

        return ToResponse(row.MorphologyCode.Trim(), keys, description);
    }

    private static List<MorphemeResponse> BuildMorphemes(List<HebrewMorpheme> morphemes, HebrewMorphologyResult decoded)
    {
        var zip = decoded.Segments.Count == morphemes.Count;
        var result = new List<MorphemeResponse>();
        var seenRoot = false;
        for (var i = 0; i < morphemes.Count; i++)
        {
            var m = morphemes[i];
            string role;
            if (m.IsRoot)
            {
                role = "root";
                seenRoot = true;
            }
            else
            {
                role = seenRoot ? "suffix" : "prefix";
            }

            MorphologyKeys keys;
            string? code;
            if (zip)
            {
                keys = decoded.Segments[i];
                code = decoded.SegmentCodes[i];
            }
            else
            {
                code = NullIfEmpty(m.Grammar);
                keys = HebrewMorphologyDecoder.Decode(code).Root;
                if (keys.IsEmpty)
                {
                    keys = HebrewMorphologyDecoder.DecodeSegment(code);
                }
            }

            result.Add(new MorphemeResponse
            {
                Role = role,
                Original = m.Hebrew ?? string.Empty,
                Strongs = NullIfEmpty(m.StrongsNumber),
                Morphology = code is null ? null : ToResponse(code, keys, null),
            });
        }

        return result;
    }

    private static MorphologyResponse ToResponse(string code, MorphologyKeys keys, string? description)
    {
        return new MorphologyResponse
        {
            Code = code,
            PartOfSpeech = keys.PartOfSpeech,
            Tense = keys.Tense,
            Voice = keys.Voice,
            Mood = keys.Mood,
            Person = keys.Person,
            Case = keys.Case,
            Number = keys.Number,
            Gender = keys.Gender,
            Degree = keys.Degree,
            Stem = keys.Stem,
            HebrewForm = keys.HebrewForm,
            State = keys.State,
            Description = description,
        };
    }

    private static List<CoMappedWordResponse> BuildCoMappedWords(IReadOnlyList<CoMappedWordRow> rows)
    {
        // parent > addedWord > sameOriginal when a word is related in several ways
        return rows
            .GroupBy(r => r.WordId)
            .Select(g => g.OrderBy(r => RelationPriority(r.Relation)).First())
            .OrderBy(r => r.PositionInVerse)
            .ThenBy(r => r.WordId)
            .Select(r => new CoMappedWordResponse
            {
                WordId = r.WordId,
                WordInContext = r.WordInContext,
                PositionInVerse = r.PositionInVerse,
                Relation = r.Relation,
            })
            .ToList();
    }

    private static int RelationPriority(string relation) => relation switch
    {
        CoMappedRelations.Parent => 0,
        CoMappedRelations.AddedWord => 1,
        _ => 2
    };

    private async Task<(int Count, List<RenderingResponse> Renderings)> GetStrongsStatsAsync(string strongs, bool isHebrew, CancellationToken token)
    {
        if (string.IsNullOrEmpty(strongs))
        {
            return (0, []);
        }

        var count = await _words.GetOccurrenceCountAsync(strongs, isHebrew, token);
        var renderings = await _words.GetRenderingsAsync(strongs, isHebrew, MaxRenderings, token);
        return (count, renderings.Select(r => new RenderingResponse { Word = r.Word, Count = r.Count }).ToList());
    }

    private async Task<NamedEntityResponse?> FindNamedEntityAsync(string strongs, int hebRefId, CancellationToken token)
    {
        // Hebrew root Strong's can carry an instance suffix ("H0085_A"); the person/place lists do not.
        var key = strongs.Split('_')[0];
        if (key.Length == 0)
        {
            return null;
        }

        var row = await _words.GetNamedEntityAsync(key, token);
        if (row is null)
        {
            return null;
        }

        var (brief, _) = LexiconTextCleaner.Clean(row.Brief);
        if (brief.Length == 0)
        {
            return null;
        }

        var entity = new NamedEntityResponse
        {
            Kind = row.Kind,
            Name = row.Name.Replace('_', ' ').Trim(),
            Brief = brief,
        };
        if (row.Kind == NamedPlaceKind && hebRefId > 0)
        {
            entity.Location = await FindLocationAsync(row.Strongs, hebRefId, token);
        }

        return entity;
    }

    // Two dataset places on one reader verse: which of them the word means is not certain, so neither is shown.
    private async Task<PlaceLocationResponse?> FindLocationAsync(string stepStrongs, int hebRefId, CancellationToken token)
    {
        var places = await _places.GetPlacesOfVerseAsync(stepStrongs, hebRefId, token);
        if (places.Count != 1)
        {
            return null;
        }

        var place = places[0];
        IReadOnlyList<GeoPlaceCandidate> candidates = place.Certainty == GeoCertainties.Secure ? [] : await _places.GetCandidatesAsync(place.Id, token);

        return PlaceLocationMapper.Build(place, candidates);
    }

    /// <summary>"H9003/{H7225G}" and "{H7225G}" become "H7225G".</summary>
    private static string CleanStrongs(string? strongs)
    {
        if (string.IsNullOrWhiteSpace(strongs))
        {
            return string.Empty;
        }

        var text = strongs.Trim();
        var open = text.IndexOf('{');
        var close = text.IndexOf('}');
        return open >= 0 && close > open ? text[(open + 1)..close].Trim() : text;
    }

    /// <summary>Omits the part when it is empty, "*" (unclear) or just the whole German word.</summary>
    private static string? CleanWordPart(string? part, string wordInContext)
    {
        var trimmed = part?.Trim();
        if (string.IsNullOrEmpty(trimmed) || trimmed == "*" || string.Equals(trimmed, wordInContext.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        return trimmed;
    }

    private static string FormatTimestamp(DateTime value)
    {
        var utc = value.Kind == DateTimeKind.Unspecified ? DateTime.SpecifyKind(value, DateTimeKind.Utc) : value.ToUniversalTime();
        return utc.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);
    }

    private static string? NullIfEmpty(string? value) => string.IsNullOrWhiteSpace(value) ? null : value;
}
