using Microsoft.Extensions.DependencyInjection.Extensions;
using UnshackledWord.Infrastructure.Seed;
using UnshackledWord.Tooling.SeedDb.Services.RepoSeed.Verbs;
using UnshackledWord.Seeding.StepBible;

namespace UnshackledWord.Tooling.SeedDb.Services.RepoSeed;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddRepoSeedServices(this IServiceCollection services)
    {
        services.AddSeedImportServices();
        services.AddScoped<ISeedVerb, ExportSeedVerb>();
        services.AddScoped<ISeedVerb, RebaseVerb>();
        services.AddScoped<ISeedVerb, AnchorCheckVerb>();
        services.AddScoped<ISeedVerb, VocabGenerateVerb>();
        services.AddScoped<ISeedVerb, VocabRootsPrefillVerb>();
        services.AddScoped<ISeedVerb, VocabDeriveVerb>();
        services.AddScoped<StepLexiconRepairService>();
        services.AddScoped<ISeedVerb, StepLexiconRepairVerb>();
        services.AddScoped<UnshackledWord.Application.Features.VerseSimilarity.IVerseTokenRepository, UnshackledWord.Infrastructure.VerseSimilarity.VerseTokenRepository>();
        services.AddScoped<UnshackledWord.Application.Features.VerseSimilarity.IVerseSimilarityRepository, UnshackledWord.Infrastructure.VerseSimilarity.VerseSimilarityRepository>();
        services.AddScoped<UnshackledWord.Application.Features.VerseSimilarity.VerseSimilarityRebuildService>();
        services.AddScoped<ISeedVerb, VerseSimilarityVerb>();
        services.AddScoped<IOfflineSeedVerb, LxxCheckVerb>();
        services.AddScoped<UnshackledWord.Application.Features.Lxx.ILxxTextRepository, UnshackledWord.Infrastructure.Lxx.LxxTextRepository>();
        services.AddScoped<UnshackledWord.Application.Features.Lxx.ILxxNtFormRepository, UnshackledWord.Infrastructure.Lxx.LxxNtFormRepository>();
        services.AddScoped<UnshackledWord.Application.Features.Lxx.LxxNtFormTagger>();
        services.AddScoped<ISeedVerb, LxxPrefillVerb>();
        services.AddScoped<ISeedVerb, LxxSeedVerb>();
        services.AddScoped<ISeedVerb, CompositionSeedVerb>();
        services.AddScoped<ISeedVerb, StrongsGermanSeedVerb>();
        services.AddScoped<ISeedVerb, GrammarAdditionsSeedVerb>();
        services.AddScoped<ISeedVerb, GrammarGlossesSeedVerb>();
        services.AddScoped<ISeedVerb, StrongsCompositionVerb>();
        services.AddScoped<ISeedVerb, CompositionFromVocabVerb>();
        services.AddScoped<ISeedVerb, CompositionToVocabVerb>();
        services.AddScoped<ISeedVerb, SyntaxCheckVerb>();
        services.AddScoped<UnshackledWord.Application.Features.Lxx.ILxxEquivalentRepository, UnshackledWord.Infrastructure.Lxx.LxxEquivalentRepository>();
        services.AddScoped<ISeedVerb, LxxEquivalentsCheckVerb>();
        services.TryAddScoped<UnshackledWord.Application.Features.Speakers.ISpeakerChapterRepository, UnshackledWord.Infrastructure.Speakers.SpeakerChapterRepository>();
        services.TryAddScoped<UnshackledWord.Application.Repositories.IVerseMappingRepository, UnshackledWord.Infrastructure.Repositories.VerseMappingRepository>();
        services.TryAddScoped<UnshackledWord.Application.Features.Lxx.ILxxReadRepository, UnshackledWord.Infrastructure.Lxx.LxxReadRepository>();
        services.TryAddScoped<UnshackledWord.Application.Features.Speakers.ISpeakerChapterReadService, UnshackledWord.Application.Features.Speakers.SpeakerChapterReadService>();
        services.AddScoped<UnshackledWord.Application.Features.Speakers.SpeakerConsistencyService>();
        services.AddScoped<ISeedVerb, SpeakerCheckVerb>();
        services.AddScoped<ISeedVerb, SpeakerTagSeedVerb>();
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton<UnshackledWord.Application.Features.GrammarSearch.IMorphologyCodeIndex, UnshackledWord.Infrastructure.GrammarSearch.MorphologyCodeIndex>();
        services.AddScoped<UnshackledWord.Application.Features.GrammarForms.IGrammarFormsRepository, UnshackledWord.Infrastructure.GrammarForms.GrammarFormsRepository>();
        services.AddScoped<UnshackledWord.Application.Features.GrammarForms.GrammarFormsRebuildService>();
        services.AddScoped<UnshackledWord.Application.Features.GrammarForms.IGrammarFormsRefresher>(sp => sp.GetRequiredService<UnshackledWord.Application.Features.GrammarForms.GrammarFormsRebuildService>());
        services.AddScoped<ISeedVerb, GrammarFormsVerb>();

        return services;
    }
}
