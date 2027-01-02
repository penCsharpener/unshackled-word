using UnshackledWord.Application.Abstractions;
using UnshackledWord.Application.Abstractions.Step;
using UnshackledWord.Domain.Models.Dbo.Step;
using UnshackledWord.Domain.Models.Extensions;
using UnshackledWord.Seeding.Abstractions;

namespace UnshackledWord.Seeding.StepBible.LexiconParser;

public sealed class StepPersonPlaceLexiconStrategy : IFileParserStrategy
{
    private readonly IFileService _fileService;
    private readonly IStepPersonPlaceRepository _repo;
    private readonly ILogger<StepPersonPlaceLexiconStrategy> _logger;
    private readonly StepLexiconStrategyFactory _factory;

    public StepPersonPlaceLexiconStrategy(IFileService fileService, IStepPersonPlaceRepository repo, ILogger<StepPersonPlaceLexiconStrategy> logger)
    {
        _fileService = fileService;
        _repo = repo;
        _logger = logger;
        _factory = new StepLexiconStrategyFactory();
    }

    // every record starts with "$========== KIND" and ends at the next line starting with '$'; the column descriptions
    // at the head of each section have no space after the '=' and "EXCLUDED OTHER" records are left out on purpose
    private const string RecordStart = "$========== ";

    public async Task SaveToDatabase(string filePath, CancellationToken token = default)
    {
        var personCount = await _repo.CountPersonsByFilterAsync(new(), token);
        var relationCount = await _repo.CountPersonRelationsByFilterAsync(new(), token);
        var placeCount = await _repo.CountPlacesByFilterAsync(new(), token);
        var otherCount = await _repo.CountOthersByFilterAsync(new(), token);

        var formCount = await _repo.CountNameFormsAsync(token);

        if (personCount > 0 && relationCount > 0 && placeCount > 0 && otherCount > 0 && formCount > 0)
        {
            return;
        }

        var lines = new List<string>();
        await foreach (var line in _fileService.ReadLinesAsync(filePath, token))
        {
            lines.Add(line);
        };

        var entities = GetEntitiesFromFile(lines).ToList();
        if (entities.Count == 0)
        {
            throw new InvalidOperationException($"No person, place or other record found in '{filePath}': has the TIPNR format changed?");
        }

        var persons = entities.OfType<PersonRecord>().ToDbo().EnumerateWithIds().ToArray();
        var places = entities.OfType<PlaceRecord>().ToDbo().EnumerateWithIds().ToArray();

        if (personCount == 0)
        {
            await _repo.BulkInsertAsync(persons, token);
        }
        else
        {
            _logger.LogInformation("Step person data already imported... {count} rows", personCount);
        }

        if (relationCount == 0)
        {
            var relations = new List<StepPersonLexiconRelationsDbo>();
            foreach (var person in persons)
            {
                person.Relations.ForEach(x => x.PersonLexiconId = person.Id);
                relations.AddRange(person.Relations);
            }

            await _repo.BulkInsertAsync(relations.EnumerateWithIds().ToArray(), token);
        }
        else
        {
            _logger.LogInformation("Step person relation data already imported... {count} rows", relationCount);
        }

        if (placeCount == 0)
        {
            await _repo.BulkInsertAsync(places, token);
        }
        else
        {
            _logger.LogInformation("Step place data already imported... {count} rows", placeCount);
        }

        if (formCount == 0)
        {
            // the ids are positions in the file, so they match rows of an earlier import of the same file
            var forms = Forms("person", entities.OfType<PersonRecord>().Select(p => p.FormStrongs))
                .Concat(Forms("place", entities.OfType<PlaceRecord>().Select(p => p.FormStrongs)));
            await _repo.BulkInsertAsync(forms.ToArray(), token);
        }

        if (otherCount == 0)
        {
            var others = entities.OfType<OtherRecord>().ToDbo().EnumerateWithIds().ToArray();
            await _repo.BulkInsertAsync(others, token);
        }
        else
        {
            _logger.LogInformation("Step other data already imported... {count} rows", otherCount);
        }
    }

    private static IEnumerable<StepNameFormDbo> Forms(string kind, IEnumerable<List<string>> entries) =>
        entries.SelectMany((strongs, index) => strongs.Distinct().Select(x => new StepNameFormDbo { Kind = kind, LexiconId = index + 1, Strongs = x }));

    private IEnumerable<ILexiconEntry<BibleEntity>> GetEntitiesFromFile(IEnumerable<string> lines)
    {
        var entryLines = new List<(LineType LineType, string Line)>();
        var recordType = LineType.None;

        foreach (var line in lines)
        {
            if (line.StartsWith('$'))
            {
                if (recordType is not LineType.None && entryLines.Count > 0)
                {
                    yield return _factory.GetLexiconStrategy(recordType).Parse(entryLines);
                }

                recordType = GetRecordType(line);
                entryLines = [];
                continue;
            }

            if (recordType is LineType.None)
            {
                continue;
            }

            var lineType = entryLines.Count == 0 ? LineType.First : GetLineType(line);
            if (lineType is not LineType.None)
            {
                entryLines.Add((lineType, line));
            }
        }

        if (recordType is not LineType.None && entryLines.Count > 0)
        {
            yield return _factory.GetLexiconStrategy(recordType).Parse(entryLines);
        }
    }

    private static LineType GetRecordType(string line)
    {
        if (!line.StartsWith(RecordStart))
        {
            return LineType.None;
        }

        return line[RecordStart.Length..] switch
        {
            var s when s.StartsWith("PERSON") => LineType.AnnouncePerson,
            var s when s.StartsWith("PLACE") => LineType.AnnouncePlace,
            var s when s.StartsWith("OTHER") => LineType.AnnounceOther,
            _ => LineType.None,
        };
    }

    // "– Named", "– Greek", "– Spelled" … all carry a form of the name; "– Total" only sums them up
    private static LineType GetLineType(string line) => line switch
    {
        _ when line.StartsWith("– Total") => LineType.None,
        _ when line.StartsWith('–') => LineType.Named,
        _ when line.StartsWith("@Briefest=") => LineType.Briefest,
        _ when line.StartsWith("@Brief=") => LineType.Brief,
        _ when line.StartsWith("@Short=") => LineType.Short,
        _ when line.StartsWith("@Article=") => LineType.Article,
        _ => LineType.None,
    };
}
