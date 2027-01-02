using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using UnshackledWord.Application.Features.AgentMapping;
using UnshackledWord.Application.Features.ApiTokens;
using UnshackledWord.Application.Features.ChapterOriginals;
using UnshackledWord.Application.Features.CrossReferences;
using UnshackledWord.Application.Features.Revision;
using UnshackledWord.Application.Features.Backup;
using UnshackledWord.Application.Features.ScriptureReferences;
using UnshackledWord.Application.Features.StrongsOccurrences;
using UnshackledWord.Application.Features.StrongsStats;
using UnshackledWord.Application.Features.VerseCounting;
using UnshackledWord.Application.Features.VerseMapping;
using UnshackledWord.Application.Features.VerseSearch;
using UnshackledWord.Application.Features.GreekEditions;
using UnshackledWord.Application.Features.WordDetail;
using UnshackledWord.Application.Repositories;

namespace UnshackledWord.Infrastructure.Repositories;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddRepositories(this IServiceCollection services)
    {
        services.AddScoped<IBibleBookRepository, BibleBookRepository>();
        services.AddScoped<IElb1871TaggingRepository, Elb1871TaggingRepository>();
        services.AddScoped<IElbDashboardRepository, ElbDashboardRepository>();
        services.AddScoped<IElb1871WordRepository, Elb1871WordRepository>();
        services.AddScoped<IElb1871VerseRepository, Elb1871VerseRepository>();
        services.AddScoped<ITskRepository, TskRepository>();
        services.AddScoped<IVerseCountingRepository, VerseCountingRepository>();
        services.AddSingleton<IVerseCountingMapProvider>(sp => new VerseCountingMapProvider(async token =>
        {
            using var scope = sp.CreateScope();
            return await scope.ServiceProvider.GetRequiredService<IVerseCountingRepository>().GetDifferingAsync(token);
        }));
        services.AddScoped<IStepBibleVerseRepository, StepBibleVerseRepository>();
        services.AddScoped<IStrongsLexiconRepository, StrongsLexiconRepository>();
        services.AddScoped<ISblTextRepository, SblTextRepository>();
        services.AddScoped<ISrWordRepository, SrWordRepository>();
        services.AddScoped<IWordDetailRepository, WordDetailRepository>();
        services.AddScoped<IVerseMappingRepository, VerseMappingRepository>();
        services.AddScoped<IRevisionRepository, RevisionRepository>();
        services.AddScoped<IRevisionService, RevisionService>();
        services.AddScoped<IRevisionCarryService, RevisionCarryService>();
        services.AddScoped<IRevisionMappingService, RevisionMappingService>();
        services.AddScoped<IRevisionWordDetailRepository, RevisionWordDetailRepository>();
        services.AddScoped<IRevisionWordDetailService, RevisionWordDetailService>();
        services.AddScoped<IHebrewMorphemeRepository, HebrewMorphemeRepository>();
        services.AddScoped<IWordDetailService, WordDetailService>();
        // Locations of Bible places (roadmap 0048)
        services.AddScoped<UnshackledWord.Application.Features.PlaceLocations.IGeoPlaceRepository, UnshackledWord.Infrastructure.PlaceLocations.GeoPlaceRepository>();
        services.AddScoped<UnshackledWord.Application.Features.PlaceLocations.IPlacesChapterService, UnshackledWord.Application.Features.PlaceLocations.PlacesChapterService>();
        services.AddScoped<IGreekEditionRepository, GreekEditionRepository>();
        services.AddScoped<IGreekEditionService, GreekEditionService>();
        services.AddScoped<IVerseMappingService, VerseMappingService>();
        services.AddScoped<UnshackledWord.Application.Features.LinkRoles.Backfill.ILinkRoleBackfillRepository, LinkRoleBackfillRepository>();
        services.AddScoped<UnshackledWord.Application.Features.LinkRoles.Backfill.LinkRoleBackfillService>();
        services.AddScoped<IChapterCrossReferenceService, ChapterCrossReferenceService>();
        services.AddScoped<IChapterOriginalsService, ChapterOriginalsService>();
        services.AddScoped<UnshackledWord.Application.Features.OriginalText.IOriginalTextService, UnshackledWord.Application.Features.OriginalText.OriginalTextService>();
        services.AddScoped<IStrongsOccurrenceService, StrongsOccurrenceService>();
        services.AddScoped<IStrongsStatsRepository, StrongsStatsRepository>();
        services.AddScoped<IStrongsSummaryService, StrongsSummaryService>();
        services.AddScoped<IWordStatsService, WordStatsService>();
        services.AddScoped<ISearchOriginalsService, SearchOriginalsService>();
        services.AddScoped<IVerseSearchRepository, VerseSearchRepository>();
        services.AddScoped<IVerseSearchService, VerseSearchService>();
        services.AddSingleton<IScriptureReferenceService, ScriptureReferenceService>();
        services.AddScoped<ISttsTagRepository, SttsTagRepository>();
        services.AddScoped<IAgentDataRepository, AgentDataRepository>();
        services.AddScoped<IAgentStoreRepository, AgentStoreRepository>();
        services.AddScoped<IAgentPackageBuilder, AgentPackageBuilder>();
        services.AddScoped<AgentProposalStore>();
        services.AddScoped<IAgentExampleExporter, AgentExampleExporter>();
        services.AddScoped<IAgentProposalService, AgentProposalService>();
        services.AddScoped<IAgentReviewRepository, AgentReviewRepository>();
        services.AddScoped<IApiTokenRepository, ApiTokenRepository>();
        services.AddScoped<UnshackledWord.Application.Features.UserAdmin.IAdminLogRepository, AdminLogRepository>();
        services.AddScoped<UnshackledWord.Application.Features.UserAdmin.IUserAdminRepository, UserAdminRepository>();
        services.AddScoped<IApiTokenService, ApiTokenService>();
        // TSK curation (roadmap 0024)
        services.AddScoped<UnshackledWord.Application.Features.TskCuration.ITskCurationRepository, UnshackledWord.Infrastructure.TskCuration.TskCurationRepository>();
        services.AddScoped<UnshackledWord.Application.Features.TskCuration.TskCurationService>();
        services.AddScoped<UnshackledWord.Application.Features.TskCuration.ITskCurationProposalRepository, UnshackledWord.Infrastructure.TskCuration.TskCurationProposalRepository>();
        services.AddScoped<UnshackledWord.Application.Features.TskCuration.TskProposalReviewService>();

        // Verse similarity (roadmap 0027)
        services.AddScoped<UnshackledWord.Application.Features.VerseSimilarity.IVerseTokenRepository, UnshackledWord.Infrastructure.VerseSimilarity.VerseTokenRepository>();
        services.AddScoped<UnshackledWord.Application.Features.VerseSimilarity.IVerseSimilarityRepository, UnshackledWord.Infrastructure.VerseSimilarity.VerseSimilarityRepository>();
        services.AddScoped<UnshackledWord.Application.Features.VerseSimilarity.VerseSimilarityRebuildService>();
        services.AddSingleton<UnshackledWord.Application.Features.VerseSimilarity.VerseSimilarityExplainerCache>();
        services.AddScoped<UnshackledWord.Application.Features.VerseSimilarity.IVerseSimilarityReadService, UnshackledWord.Application.Features.VerseSimilarity.VerseSimilarityReadService>();

        // MACULA syntax reader (roadmap 0033.5)
        services.AddScoped<UnshackledWord.Application.Features.Macula.ISyntaxChapterRepository, UnshackledWord.Infrastructure.Macula.SyntaxChapterRepository>();
        services.AddScoped<UnshackledWord.Application.Features.Macula.ISyntaxChapterReadService, UnshackledWord.Application.Features.Macula.SyntaxChapterReadService>();
        services.AddScoped<UnshackledWord.Application.Features.Speakers.ISpeakerChapterRepository, UnshackledWord.Infrastructure.Speakers.SpeakerChapterRepository>();
        services.AddScoped<UnshackledWord.Application.Features.Speakers.ISpeakerChapterReadService, UnshackledWord.Application.Features.Speakers.SpeakerChapterReadService>();
        services.AddScoped<UnshackledWord.Application.Features.Speakers.ISpeakerTagRepository, UnshackledWord.Infrastructure.Speakers.SpeakerTagRepository>();
        services.AddScoped<UnshackledWord.Application.Features.Speakers.SpeakerTagService>();
        services.AddScoped<UnshackledWord.Application.Features.Speakers.ISpeakerProposalRepository, UnshackledWord.Infrastructure.Speakers.SpeakerProposalRepository>();
        services.AddScoped<UnshackledWord.Application.Features.Speakers.SpeakerProposalService>();
        services.AddScoped<UnshackledWord.Application.Features.Speakers.ISpeakerOpenRepository, UnshackledWord.Infrastructure.Speakers.SpeakerOpenRepository>();
        services.AddScoped<UnshackledWord.Application.Features.Speakers.SpeakerOpenService>();
        // AI mode speaker-tag (roadmap 0041.8a): reads and packages; no run can be started yet
        services.AddScoped<UnshackledWord.Application.Features.Speakers.AiRun.ISpeakerRunDataRepository, UnshackledWord.Infrastructure.Speakers.AiRun.SpeakerRunDataRepository>();
        services.AddScoped<UnshackledWord.Application.Features.Speakers.AiRun.SpeakerPackageLoader>();
        services.AddScoped<UnshackledWord.Infrastructure.Speakers.AiRun.SpeakerRunRepository>();
        services.AddScoped<UnshackledWord.Infrastructure.Speakers.AiRun.SpeakerTagger>();
        services.AddScoped<UnshackledWord.Infrastructure.Speakers.AiRun.SpeakerRunService>();
        services.AddScoped<UnshackledWord.Infrastructure.Speakers.AiRun.SpeakerRunExecutor>();
        services.AddScoped<UnshackledWord.Application.Features.Speakers.AiRun.ISpeakerReviewRepository, UnshackledWord.Infrastructure.Speakers.AiRun.SpeakerReviewRepository>();
        services.AddScoped<UnshackledWord.Application.Features.Speakers.AiRun.SpeakerReviewService>();

        // Word composition of Strong's entries (roadmap 0034)
        services.AddScoped<UnshackledWord.Application.Features.Composition.IStrongsCompositionRepository, UnshackledWord.Infrastructure.Composition.StrongsCompositionRepository>();

        // German texts of Strong's entries (roadmap 0036)
        services.AddScoped<UnshackledWord.Application.Features.StrongsGerman.IStrongsGermanTextRepository, UnshackledWord.Infrastructure.StrongsGerman.StrongsGermanTextRepository>();
        services.AddScoped<UnshackledWord.Application.Features.StrongsGerman.StrongsGermanReviewService>();
        services.AddScoped<UnshackledWord.Infrastructure.StrongsGerman.StrongsGermanRunRepository>();
        services.AddScoped<UnshackledWord.Infrastructure.StrongsGerman.StrongsGermanTranslator>();
        services.AddScoped<UnshackledWord.Infrastructure.StrongsGerman.StrongsGermanTranslateService>();
        services.AddScoped<UnshackledWord.Infrastructure.StrongsGerman.StrongsGermanRunExecutor>();
        services.AddScoped<UnshackledWord.Infrastructure.GrammarForms.Glosses.FormGlossRepository>();
        services.AddScoped<UnshackledWord.Application.Features.GrammarForms.Glosses.IFormGlossRepository>(sp => sp.GetRequiredService<UnshackledWord.Infrastructure.GrammarForms.Glosses.FormGlossRepository>());
        services.AddScoped<UnshackledWord.Infrastructure.GrammarForms.Glosses.FormGlosser>();
        services.AddScoped<UnshackledWord.Infrastructure.GrammarForms.Glosses.FormGlossRunService>();
        services.AddScoped<UnshackledWord.Infrastructure.GrammarForms.Glosses.FormGlossRunExecutor>();
        services.AddScoped<UnshackledWord.Infrastructure.GrammarForms.FormFill.FormFillRepository>();
        services.AddScoped<UnshackledWord.Application.Features.GrammarForms.FormFill.IFormFillRepository>(sp => sp.GetRequiredService<UnshackledWord.Infrastructure.GrammarForms.FormFill.FormFillRepository>());
        services.AddScoped<UnshackledWord.Infrastructure.GrammarForms.FormFill.FormFiller>();
        services.AddScoped<UnshackledWord.Infrastructure.GrammarForms.FormFill.FormFillRunService>();
        services.AddScoped<UnshackledWord.Infrastructure.GrammarForms.FormFill.FormFillRunExecutor>();

        // Septuagint reader (roadmap 0028.4)
        services.AddScoped<UnshackledWord.Application.Features.Lxx.ILxxReadRepository, UnshackledWord.Infrastructure.Lxx.LxxReadRepository>();
        services.AddScoped<UnshackledWord.Application.Features.Lxx.ILxxStrongsOccurrenceRepository, UnshackledWord.Infrastructure.Lxx.LxxStrongsOccurrenceRepository>();
        services.AddScoped<UnshackledWord.Application.Features.Lxx.ILxxNtFormRepository, UnshackledWord.Infrastructure.Lxx.LxxNtFormRepository>();
        services.AddScoped<UnshackledWord.Application.Features.Lxx.LxxNtFormTagger>();
        services.AddScoped<UnshackledWord.Application.Features.Lxx.ILxxChapterReadService, UnshackledWord.Application.Features.Lxx.LxxChapterReadService>();
        services.AddScoped<UnshackledWord.Application.Features.Lxx.ILxxWordReadService, UnshackledWord.Application.Features.Lxx.LxxWordReadService>();
        services.AddScoped<UnshackledWord.Application.Features.Lxx.ILxxEquivalentReadRepository, UnshackledWord.Infrastructure.Lxx.LxxEquivalentReadRepository>();
        services.AddScoped<UnshackledWord.Application.Features.Lxx.LxxEquivalentResolver>();
        services.AddScoped<UnshackledWord.Application.Features.Lxx.LxxStrongsEquivalentService>();
        // Roadmap 0028.7: run mode lxx-tag; AgentPackageBuilder and AgentProposalService hand lxx-tag packages to these two.
        services.AddScoped<UnshackledWord.Application.Features.AgentMapping.Lxx.ILxxAgentDataRepository, UnshackledWord.Infrastructure.Lxx.LxxAgentDataRepository>();
        services.AddScoped<UnshackledWord.Application.Features.AgentMapping.Lxx.ILxxAgentPackageBuilder, UnshackledWord.Application.Features.AgentMapping.Lxx.LxxAgentPackageBuilder>();
        services.AddScoped<UnshackledWord.Application.Features.AgentMapping.Lxx.ILxxProposalSubmitter, UnshackledWord.Application.Features.AgentMapping.Lxx.LxxProposalSubmitter>();
        // Roadmap 0028.7f: LXX review page (endpoints still to do)
        services.AddSingleton<UnshackledWord.Application.Features.Lxx.Review.ILxxLexiconSource, UnshackledWord.Infrastructure.Lxx.LxxLexiconCache>();
        services.AddScoped<UnshackledWord.Application.Features.Lxx.Review.ILxxReviewRepository, UnshackledWord.Infrastructure.Lxx.LxxReviewRepository>();
        services.AddScoped<UnshackledWord.Application.Features.Lxx.Review.LxxReviewService>();
        // Grammar search (roadmap 0029)
        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton<UnshackledWord.Application.Features.GrammarSearch.IMorphologyCodeIndex, UnshackledWord.Infrastructure.GrammarSearch.MorphologyCodeIndex>();
        services.AddScoped<UnshackledWord.Application.Features.GrammarSearch.IGrammarSearchRepository, UnshackledWord.Infrastructure.GrammarSearch.GrammarSearchRepository>();
        services.AddScoped<UnshackledWord.Application.Features.GrammarSearch.GrammarFilterResolver>();
        services.AddScoped<UnshackledWord.Application.Features.GrammarSearch.IGrammarSearchService, UnshackledWord.Application.Features.GrammarSearch.GrammarSearchService>();
        // Grammar forms (roadmap 0037)
        services.AddScoped<UnshackledWord.Application.Features.GrammarForms.IGrammarFormsRepository, UnshackledWord.Infrastructure.GrammarForms.GrammarFormsRepository>();
        services.AddScoped<UnshackledWord.Application.Features.GrammarForms.ILemmaFormsReadRepository, UnshackledWord.Infrastructure.GrammarForms.LemmaFormsReadRepository>();
        services.AddScoped<UnshackledWord.Application.Features.GrammarForms.GrammarFormsRebuildService>();
        services.AddScoped<UnshackledWord.Infrastructure.GrammarForms.GrammarFormAdditionRepository>();
        services.AddScoped<UnshackledWord.Application.Features.GrammarForms.IGrammarFormAdditionRepository>(sp =>
            sp.GetRequiredService<UnshackledWord.Infrastructure.GrammarForms.GrammarFormAdditionRepository>());
        services.AddScoped<UnshackledWord.Application.Features.GrammarForms.GrammarFormAdditionService>();
        services.AddScoped<UnshackledWord.Application.Features.GrammarForms.IGrammarFormsRefresher>(sp => sp.GetRequiredService<UnshackledWord.Application.Features.GrammarForms.GrammarFormsRebuildService>());
        services.AddScoped<UnshackledWord.Application.Features.GrammarForms.IGrammarOccurrenceService, UnshackledWord.Application.Features.GrammarForms.GrammarOccurrenceService>();

        // Colour layers (roadmap 0044)
        services.AddScoped<UnshackledWord.Application.Features.ColorLayers.IColorLayerRepository, UnshackledWord.Infrastructure.ColorLayers.ColorLayerRepository>();
        services.AddScoped<UnshackledWord.Application.Features.ColorLayers.ColorLayerService>();
        services.AddScoped<UnshackledWord.Application.Features.ColorLayers.IColorGroupRepository, UnshackledWord.Infrastructure.ColorLayers.ColorGroupRepository>();
        services.AddScoped<UnshackledWord.Application.Features.ColorLayers.ColorGroupService>();
        services.AddScoped<UnshackledWord.Application.Features.ColorLayers.IColorSpanRepository, UnshackledWord.Infrastructure.ColorLayers.ColorSpanRepository>();
        services.AddScoped<UnshackledWord.Application.Features.ColorLayers.ColorChapterService>();
        services.AddScoped<UnshackledWord.Application.Features.ColorLayers.IColorBulkTagRepository, UnshackledWord.Infrastructure.ColorLayers.ColorBulkTagRepository>();
        services.AddScoped<UnshackledWord.Application.Features.ColorLayers.ColorBulkTagService>();

        // Notes (roadmap 0023)
        services.AddScoped<UnshackledWord.Application.Features.Notes.INoteRepository, UnshackledWord.Infrastructure.Notes.NoteRepository>();
        services.AddScoped<UnshackledWord.Application.Features.Notes.NoteService>();
        services.AddScoped<UnshackledWord.Application.Features.Notes.NoteReviewService>();
        services.AddScoped<UnshackledWord.Application.Features.Notes.NoteExportService>();
        services.AddScoped<UnshackledWord.Application.Features.Dashboard.IOpenCountsRepository, UnshackledWord.Infrastructure.Dashboard.OpenCountsRepository>();
        services.AddScoped<UnshackledWord.Infrastructure.Notes.NoteFileService>();

        // Printed editions (roadmap 0040)
        services.AddScoped<UnshackledWord.Application.Features.PrintLayouts.IPrintLayoutRepository, UnshackledWord.Infrastructure.PrintLayouts.PrintLayoutRepository>();
        services.AddScoped<UnshackledWord.Application.Features.PrintLayouts.PrintLayoutService>();
        services.AddScoped<UnshackledWord.Application.Features.Books.ILibraryRepository, UnshackledWord.Infrastructure.Books.LibraryRepository>();
        services.AddScoped<UnshackledWord.Application.Features.Books.BookService>();
        services.AddScoped<UnshackledWord.Application.Features.Books.ILibraryTransferRepository, UnshackledWord.Infrastructure.Books.LibraryRepository>();
        services.AddScoped<UnshackledWord.Application.Features.Books.LibraryTransferService>();
        services.AddScoped<UnshackledWord.Application.Features.Books.IMyBooksRepository, UnshackledWord.Infrastructure.Books.MyBooksRepository>();
        services.AddScoped<UnshackledWord.Application.Features.Books.MyBooksService>();
        services.AddScoped<UnshackledWord.Application.Features.Books.AuthorService>();
        services.AddScoped<UnshackledWord.Application.Features.Books.PublisherService>();
        services.AddScoped<UnshackledWord.Application.Features.Books.IReadingRepository, UnshackledWord.Infrastructure.Books.ReadingRepository>();
        services.AddScoped<UnshackledWord.Application.Features.Books.ReadingService>();
        services.AddScoped<UnshackledWord.Application.Features.Books.IStudyGoalRepository, UnshackledWord.Infrastructure.Books.StudyGoalRepository>();
        services.AddScoped<UnshackledWord.Application.Features.Books.StudyGoalService>();
        services.AddScoped<UnshackledWord.Application.Features.Books.IBookNoteRepository, UnshackledWord.Infrastructure.Books.BookNoteRepository>();
        services.AddScoped<UnshackledWord.Application.Features.Books.BookNoteService>();
        services.AddScoped<UnshackledWord.Application.Features.Books.BookNoteDownloadService>();
        services.AddScoped<UnshackledWord.Application.Features.PrintLayouts.IPrintBibleTextReader, UnshackledWord.Infrastructure.PrintLayouts.PrintBibleTextReader>();
        services.AddScoped<UnshackledWord.Application.Features.PrintLayouts.PrintLayoutColumnsService>();
        services.AddScoped<UnshackledWord.Application.Features.PrintLayouts.PrintPageService>();
        services.AddScoped<UnshackledWord.Application.Features.PrintLayouts.PrintProposalService>();

        // Reading progress (roadmap 0038)
        services.AddScoped<UnshackledWord.Application.Features.Reading.IReadingRepository, UnshackledWord.Infrastructure.Reading.ReadingRepository>();
        services.AddScoped<UnshackledWord.Application.Features.Reading.ReadingService>();
        services.AddScoped<UnshackledWord.Application.Features.Dashboard.IActivityRepository, UnshackledWord.Infrastructure.Dashboard.ActivityRepository>();
        services.AddScoped<UnshackledWord.Application.Features.Dashboard.ActivityService>();
        services.AddScoped<IAgentRunRepository, AgentRunRepository>();
        services.AddScoped<UnshackledWord.Application.Features.AgentMapping.Scoring.IAgentScoreRepository, AgentScoreRepository>();
        services.AddScoped<UnshackledWord.Application.Features.AgentMapping.Scoring.IAgentScoreService, UnshackledWord.Application.Features.AgentMapping.Scoring.AgentScoreService>();
        services.AddScoped<UnshackledWord.Application.Features.AgentMapping.Scoring.IAgentReferenceFreezer, UnshackledWord.Application.Features.AgentMapping.Scoring.AgentReferenceFreezer>();
        services.AddSingleton<UnshackledWord.Application.Features.AgentMapping.Scoring.IAgentReferenceStore>(sp => UnshackledWord.Application.Features.AgentMapping.Scoring.AgentReferenceStore.FromConfiguration(sp.GetRequiredService<Microsoft.Extensions.Configuration.IConfiguration>()));
        // Admin runtime settings (migration 0066); every run service resolves its token cap through IAgentRunCaps
        services.AddScoped<UnshackledWord.Application.Features.RuntimeSettings.IAppSettingsRepository, UnshackledWord.Infrastructure.RuntimeSettings.AppSettingsRepository>();
        services.AddScoped<UnshackledWord.Application.Features.RuntimeSettings.IAgentRunCaps, UnshackledWord.Application.Features.RuntimeSettings.AgentRunCaps>();
        services.AddScoped<IAgentRunService, AgentRunService>();
        services.AddScoped<AgentRunExecutor>();
        // Dictionary forms by agent (roadmap 0022.13); the executor writes through VocabEntryEditor (registered by the API host).
        services.AddScoped<UnshackledWord.Infrastructure.Vocab.VocabFormRepository>();
        services.AddScoped<UnshackledWord.Infrastructure.Vocab.VocabFormRunService>();
        services.AddScoped<UnshackledWord.Infrastructure.Vocab.VocabFormRunExecutor>();
        services.AddScoped<UnshackledWord.Infrastructure.Vocab.VocabRootRunRepository>();
        services.AddScoped<UnshackledWord.Infrastructure.Vocab.VocabRootRunService>();
        services.AddScoped<UnshackledWord.Infrastructure.Vocab.VocabRootRunExecutor>();
        // Word composition by agent (roadmap 0034.9).
        services.AddScoped<UnshackledWord.Infrastructure.Composition.CompositionRunRepository>();
        services.AddScoped<UnshackledWord.Application.Features.Composition.Review.ICompositionReviewRepository, UnshackledWord.Infrastructure.Composition.CompositionReviewRepository>();
        services.AddScoped<UnshackledWord.Application.Features.Composition.Review.CompositionReviewService>();
        services.AddScoped<UnshackledWord.Infrastructure.Composition.CompositionCoverageRepository>();
        services.AddScoped<UnshackledWord.Infrastructure.Composition.CompositionRunService>();
        services.AddScoped<UnshackledWord.Infrastructure.Composition.CompositionRunExecutor>();
        services.AddSingleton<UnshackledWord.Infrastructure.AgentModels.AgentModelClientFactory>();
        services.AddSingleton<IAgentModelClientFactory>(sp => sp.GetRequiredService<UnshackledWord.Infrastructure.AgentModels.AgentModelClientFactory>());
        services.AddSingleton<IAgentModelLister>(sp => sp.GetRequiredService<UnshackledWord.Infrastructure.AgentModels.AgentModelClientFactory>());
        services.AddSingleton<IAgentPromptProvider>(sp => AgentPromptProvider.FromConfiguration(sp.GetRequiredService<Microsoft.Extensions.Configuration.IConfiguration>()));
        services.TryAddSingleton(TimeProvider.System);
        return services;
    }
}
