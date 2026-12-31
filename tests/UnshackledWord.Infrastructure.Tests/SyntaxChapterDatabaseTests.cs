using Npgsql;
using UnshackledWord.Application.Features.Macula;
using UnshackledWord.Infrastructure.Macula;

namespace UnshackledWord.Infrastructure.Tests;

/// <summary>
/// Roadmap 0033.5 against a database with the MACULA import (0033.3/0033.4): the chapter reads of the syntax endpoint (Rev 1, John 1, Gen 1).
/// Read only. Skipped without <c>UNSHACKLEDWORD_TEST_POSTGRES</c> and when the MACULA tables hold no aligned tokens.
/// </summary>
public class SyntaxChapterDatabaseTests
{
    private const string EnvVar = "UNSHACKLEDWORD_TEST_POSTGRES";

    private static async Task<SyntaxChapterReadService> ServiceOrSkipAsync()
    {
        var connectionString = Environment.GetEnvironmentVariable(EnvVar);
        Assert.SkipWhen(string.IsNullOrWhiteSpace(connectionString), $"{EnvVar} is not set.");

        var service = new SyntaxChapterReadService(new SyntaxChapterRepository(new VerseCountingRepositoryTests.DirectFactory(connectionString!)));
        var probe = await service.GetChapterAsync(66, 1, TestContext.Current.CancellationToken);
        Assert.SkipWhen(probe is null || probe.Verses.Count == 0, "MACULA Greek is not imported in this database.");
        return service;
    }

    [Fact]
    public async Task Revelation1_ArticleDependsOnTheosAsDet()
    {
        var service = await ServiceOrSkipAsync();

        var response = await service.GetChapterAsync(66, 1, TestContext.Current.CancellationToken);

        var verse = response!.Verses.Single(v => v.Verse == 1);
        verse.Words.ShouldContain(w => w.Relation == "det" && w.Head != null && w.Head.Form.Contains("θεὸς") && w.Head.Verse == 1);
    }

    [Fact]
    public async Task John1_AutouOfVerse3RefersToLogosOfVerse1()
    {
        var service = await ServiceOrSkipAsync();

        var response = await service.GetChapterAsync(43, 1, TestContext.Current.CancellationToken);

        response!.Verses.Single(v => v.Verse == 3).Words
            .ShouldContain(w => w.Referents != null && w.Referents.Any(r => r.Chapter == 1 && r.Verse == 1 && r.Form.Normalize().ToLowerInvariant().Contains("λόγος")));
    }

    [Fact]
    public async Task Genesis1_Verse5_SecondQaraHasAnImpliedSubject()
    {
        var service = await ServiceOrSkipAsync();
        var response = await service.GetChapterAsync(1, 5, TestContext.Current.CancellationToken);
        Assert.SkipWhen(response!.Verses.Count == 0, "MACULA Hebrew is not imported in this database.");
        response = await service.GetChapterAsync(1, 1, TestContext.Current.CancellationToken);

        response!.Verses.Single(v => v.Verse == 5).Words
            .ShouldContain(w => w.SubjectRefs != null && w.SubjectRefs.Any(s => s.Chapter == 1 && s.Verse == 5));
    }

    [Fact]
    public async Task EmptyOrUnknownChapter_GivesNoVerses()
    {
        var service = await ServiceOrSkipAsync();

        (await service.GetChapterAsync(66, 23, TestContext.Current.CancellationToken))!.Verses.ShouldBeEmpty();
    }
}
