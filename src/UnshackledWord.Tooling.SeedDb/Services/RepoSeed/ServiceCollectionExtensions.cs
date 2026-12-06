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
        services.AddScoped<ISeedVerb, StrongsCompositionVerb>();
        services.AddScoped<ISeedVerb, CompositionFromVocabVerb>();
        services.AddScoped<ISeedVerb, CompositionToVocabVerb>();
        services.AddScoped<ISeedVerb, SyntaxCheckVerb>();

        return services;
    }
}
