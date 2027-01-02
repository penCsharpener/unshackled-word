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

    public StepPersonPlaceLexiconStrategy(IFileService fileService, IStepPersonPlaceRepository repo, ILogger<StepPersonPlaceLexiconStrategy> logger)
    {
        _fileService = fileService;
        _repo = repo;
        _logger = logger;
    }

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

        var entities = StepNameRecordReader.Read(lines).ToList();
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
}
