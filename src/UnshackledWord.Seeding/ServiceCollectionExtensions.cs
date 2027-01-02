using Microsoft.Extensions.DependencyInjection.Extensions;
using UnshackledWord.Seeding.AiMappingImport;
using UnshackledWord.Seeding.Catalog;
using UnshackledWord.Seeding.Derived;
using UnshackledWord.Seeding.ElberfelderParser;
using UnshackledWord.Seeding.Macula;
using UnshackledWord.Seeding.Morphology;
using UnshackledWord.Seeding.RevisionSeed;
using UnshackledWord.Seeding.SBL;
using UnshackledWord.Seeding.StatisticalRestorationGnt;
using UnshackledWord.Seeding.StepBible;
using UnshackledWord.Seeding.PrintLayouts;
using UnshackledWord.Seeding.SttsSeed;
using UnshackledWord.Seeding.Swete;
using UnshackledWord.Seeding.Tsk;

namespace UnshackledWord.Seeding;

public static class ServiceCollectionExtensions
{
    /// <summary>
    /// Registers the base seed runners (Stts tags, revision levels, Elberfelder 1871 text and verses, the STEP Bible importers) and their helpers.
    /// </summary>
    public static IServiceCollection AddSeedingServices(this IServiceCollection services)
    {
        services.AddScoped<SttsSeedRunner>();
        services.AddScoped<RevisionLevelSeedRunner>();
        services.AddElberfelder1871Services();
        services.AddSingleton<ParseHelper>();
        services.AddStepRunner();
        services.AddOtherSeedRunners();
        services.AddDerivedSeedRunners();
        services.AddSetupStatus();
        return services;
    }

    /// <summary>
    /// Registers the runners of the <c>other</c> group (morphology, TSK, Statistical Restoration, SBL, AI mappings, LXX, revision seed) with their
    /// strategies, downloaders and repositories (roadmap 0031.8).
    /// </summary>
    public static IServiceCollection AddOtherSeedRunners(this IServiceCollection services)
    {
        services.AddScoped<MorphologySeedRunner>();
        services.AddScoped<TskRunner>();
        services.AddScoped<TskStrategy>();
        services.AddScoped<TskTextReader>();
        services.AddScoped<TskCurationSeedRunner>();
        services.AddScoped<PrintLayoutSeedRunner>();
        services.AddScoped<SrRunner>();
        services.AddScoped<SrTsvParserStrategy>();
        services.AddScoped<SrTxtParserStrategy>();
        services.AddHttpClient<GithubFileDownloader>(client =>
        {
            client.BaseAddress = new Uri("https://github.com/");
        });
        services.AddScoped<SblTextDownloader>();
        services.AddScoped<SblApparatusDownloader>();
        services.AddScoped<SblGntTextStrategy>();
        services.AddScoped<SblGntApparatusStrategy>();
        services.AddScoped<SblRunner>();
        services.AddHttpClient("Github", client =>
        {
            client.BaseAddress = new Uri("https://github.com/");
        });
        services.AddScoped<AiMappingImportRunner>();
        services.AddScoped<AiMappingImportRunnerRepository>();
        services.TryAddScoped<UnshackledWord.Application.Features.Lxx.ILxxTextRepository, UnshackledWord.Infrastructure.Lxx.LxxTextRepository>();
        services.TryAddScoped<UnshackledWord.Application.Features.Lxx.ILxxEquivalentRepository, UnshackledWord.Infrastructure.Lxx.LxxEquivalentRepository>();
        services.AddScoped<UnshackledWord.Application.Features.Lxx.LxxEquivalentService>();
        services.AddScoped<LxxSourceLoader>();
        services.AddScoped<LxxTextImporter>();
        services.AddScoped<LxxTagSeedRunner>();
        services.AddScoped<UnshackledWord.Seeding.Composition.CompositionSeedRunner>();
        services.AddScoped<UnshackledWord.Seeding.Speakers.SpeakerSeedRunner>();
        services.AddScoped<UnshackledWord.Seeding.Speakers.SpeakerTagSeedRunner>();
        services.AddScoped<UnshackledWord.Seeding.ColorLayers.ColorLayerSeedRunner>();
        services.TryAddScoped<UnshackledWord.Application.Features.Speakers.ISpeakerSourceRepository, UnshackledWord.Infrastructure.Speakers.SpeakerSourceRepository>();
        services.AddHttpClient<UnshackledWord.Seeding.Speakers.SpeakerDownloader>(client =>
        {
            client.Timeout = TimeSpan.FromMinutes(10);
            client.DefaultRequestHeaders.UserAgent.ParseAdd("UnshackledWord-SeedDb");
        });
        services.AddScoped<UnshackledWord.Seeding.Speakers.SpeakerSourceImporter>();
        services.TryAddScoped<UnshackledWord.Application.Features.PlaceLocations.IGeoPlaceRepository, UnshackledWord.Infrastructure.PlaceLocations.GeoPlaceRepository>();
        services.AddHttpClient<UnshackledWord.Seeding.PlaceLocations.PlaceLocationDownloader>(client =>
        {
            client.Timeout = TimeSpan.FromMinutes(10);
            client.DefaultRequestHeaders.UserAgent.ParseAdd("UnshackledWord-SeedDb");
        });
        services.AddScoped<UnshackledWord.Seeding.PlaceLocations.PlaceLocationImporter>();
        services.AddScoped<UnshackledWord.Seeding.StrongsGerman.StrongsGermanSeedRunner>();
        services.AddScoped<UnshackledWord.Seeding.GrammarForms.GrammarFormAdditionsSeedRunner>();
        services.AddScoped<UnshackledWord.Seeding.Derived.GrammarFormsRebuildRunner>();
        services.AddScoped<UnshackledWord.Seeding.GrammarForms.GrammarFormGlossesSeedRunner>();
        services.AddHttpClient<SweteDownloader>();
        services.TryAddScoped<UnshackledWord.Application.Features.Macula.IMaculaTokenRepository, UnshackledWord.Infrastructure.Macula.MaculaTokenRepository>();
        services.AddHttpClient<MaculaDownloader>(client =>
        {
            // the 84 MB Hebrew TSV and the GitHub API (which rejects requests without a User-Agent)
            client.Timeout = TimeSpan.FromMinutes(30);
            client.DefaultRequestHeaders.UserAgent.ParseAdd("UnshackledWord-SeedDb");
        });
        services.TryAddScoped<UnshackledWord.Application.Features.Composition.IStrongsDictionaryRepository, UnshackledWord.Infrastructure.Composition.StrongsDictionaryRepository>();
        services.AddHttpClient<UnshackledWord.Seeding.OpenScriptures.StrongsDictionaryDownloader>(client =>
        {
            client.Timeout = TimeSpan.FromMinutes(5);
            client.DefaultRequestHeaders.UserAgent.ParseAdd("UnshackledWord-SeedDb");
        });
        services.AddScoped<UnshackledWord.Seeding.OpenScriptures.StrongsDictionaryImporter>();
        services.AddScoped<MaculaAlignmentService>();
        services.AddScoped<MaculaImporter>();
        services.AddScoped<RevisionSeedRunner>();
        return services;
    }

    /// <summary>
    /// Registers the runners of the <c>derived</c> group (verse similarity and the materialized view refresh, roadmap 0031.9) and what they need when the
    /// host has not registered it already (the verse similarity services, the vocab view refresher). The host binds the <c>VerseSimilarity</c> options.
    /// </summary>
    public static IServiceCollection AddDerivedSeedRunners(this IServiceCollection services)
    {
        services.TryAddScoped<UnshackledWord.Application.Features.VerseSimilarity.IVerseTokenRepository, UnshackledWord.Infrastructure.VerseSimilarity.VerseTokenRepository>();
        services.TryAddScoped<UnshackledWord.Application.Features.VerseSimilarity.IVerseSimilarityRepository, UnshackledWord.Infrastructure.VerseSimilarity.VerseSimilarityRepository>();
        services.TryAddScoped<UnshackledWord.Application.Features.VerseSimilarity.VerseSimilarityRebuildService>();
        services.TryAddScoped<UnshackledWord.Infrastructure.Vocab.VocabRenderingsRefresher>();
        services.AddScoped<VerseSimilarityRunner>();
        services.AddScoped<StrongsLinkRunner>();
        services.AddScoped<StrongsCompositionRunner>();
        services.AddScoped<StatsViewsRunner>();
        return services;
    }

    /// <summary>Registers the service behind <c>GET api/admin/setup</c> (table counts per catalog step).</summary>
    public static IServiceCollection AddSetupStatus(this IServiceCollection services)
    {
        services.AddScoped<SetupStatusService>();
        services.AddSingleton<SetupRunState>();
        services.AddSingleton<SeedStepRunner>();
        services.AddOptions<SeedingOptions>().BindConfiguration(SeedingOptions.SectionName);
        return services;
    }
}
