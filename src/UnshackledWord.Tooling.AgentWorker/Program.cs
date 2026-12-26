using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Serilog;
using UnshackledWord.Application.Features.AgentMapping;
using UnshackledWord.Application.Features.AiKeys;
using UnshackledWord.Domain.WebApi.Maintainer;
using UnshackledWord.Infrastructure.AiKeys;
using UnshackledWord.Infrastructure.Composition;
using UnshackledWord.Infrastructure.StrongsGerman;
using UnshackledWord.Infrastructure.Extensions;
using UnshackledWord.Infrastructure.Observability;
using UnshackledWord.Infrastructure.Repositories;
using UnshackledWord.Infrastructure.Vocab;
using UnshackledWord.Persistence.Postgres.Extensions;

namespace UnshackledWord.Tooling.AgentWorker;

/// <summary>
/// Thin command line for the agent worker (roadmap 0016.6): the same services as the API's <c>api/maintainer/agent-runs</c> endpoints
/// (<see cref="IAgentRunService"/> and <see cref="AgentRunExecutor"/>), run in this process. Replaces <c>Tooling.AiWorker</c>.
/// <code>
/// estimate --book 41 --from 1:1 --to 1:8 --profile ollama [--model tag] [--mode redo|fill-open|lemma|lxx-tag]
/// run      --book 41 --from 1:1 --to 1:8 --profile ollama --user 4 [--model tag] [--mode ...] [--max-tokens N] [--max-cost USD]
/// key:     runs pay with the stored key of --user (Konto › KI-Schlüssel; needs AiKeys:MasterKeys in the secrets JSON). Only without one,
///          the env var AGENTWORKER_API_KEY is used (local experiments); with neither the command stops and names both.
/// --model: must be one of the profile's curated models (default model or AgentMapping:Profiles:*:Models); a free tag is rejected.
/// lxx-tag (roadmap 0028.7): an OT book, chapters and verses in Rahlfs numbering, e.g. --book 8 --from 1:1 --to 4:22 --mode lxx-tag
///          [--include-confirmed] also tags units whose words are all confirmed; [--text-form og|th] one Daniel text form (0028.7f)
/// composition (roadmap 0034.9): estimate|run --mode composition --lang greek|hebrew|aramaic [--from-rank N --to-rank M] [--limit N] [--batch-size N]
///          [--include-checked] --profile ... [--model tag] [--user 4] [--max-tokens N] [--max-cost USD]; no --book/--from/--to
/// strongs-german (roadmap 0036.2): estimate|run --mode strongs-german [--limit N (entry cap, default 100)] [--include-rejected] --profile ... [--model tag] [--user 4]
///          [--max-tokens N] [--max-cost USD]; entries without German text, most frequent first; no --book/--from/--to
/// resume   --run 12 --user 4 (whose key pays) [--max-tokens N] [--max-cost USD]; picks the executor by the mode of the run (vocab-form, vocab-root, composition, strongs-german, speaker-tag, else the verse runs)
/// list
/// </code>
/// </summary>
public partial class Program
{
    private const string ServiceName = "unshackledword-agentworker";
    private const string EnvKeyName = "AGENTWORKER_API_KEY";

    public static async Task<int> Main(string[] args)
    {
        var builder = Host.CreateApplicationBuilder(args);
        builder.Configuration.AddEnvironmentVariables("UNSHACKLEDWORD_");
        AddLocalSecrets(builder.Configuration);
        builder.Services.AddSerilog((_, logger) => logger.ReadFrom.Configuration(builder.Configuration).WriteToTelemetry(builder.Configuration, ServiceName).ProtectAiSecrets());
        builder.AddUnshackledTelemetry(ServiceName);
        builder.Services.AddPostgresPersistence();
        builder.Services.AddInfrastructureServices();
        builder.Services.AddRepositories();

        // Roadmap 0032.5/0032.8: runs resolve the stored key of --user (the master key comes from the secrets JSON); only when the user has none,
        // the env var is used. It is read here and handed over in memory, never bound through configuration.
        builder.Services.AddAiKeys(builder.Configuration);
        var envKey = Environment.GetEnvironmentVariable(EnvKeyName);
        builder.Services.AddScoped<AiKeyResolver>();
        builder.Services.AddScoped<IAiKeyResolver>(sp => new EnvFallbackKeyResolver(sp.GetRequiredService<AiKeyResolver>(), envKey, EnvKeyName));

        using var host = builder.Build();
        var options = new Options(args);

        try
        {
            using var scope = host.Services.CreateScope();

            return await RunAsync(options, scope.ServiceProvider);
        }
        catch (Exception e)
        {
            Console.Error.WriteLine(e.Message);

            return 1;
        }
    }

    private static async Task<int> RunAsync(Options o, IServiceProvider services)
    {
        var service = services.GetRequiredService<IAgentRunService>();
        var runs = services.GetRequiredService<IAgentRunRepository>();

        foreach (var error in AgentProfiles.From(services.GetRequiredService<IConfiguration>()).Validate())
        {
            Console.Error.WriteLine("config: " + error);

            return 2;
        }

        switch (o.Command)
        {
            case "estimate" when o.IsStrongsGerman:
            {
                var result = await services.GetRequiredService<StrongsGermanTranslateService>().EstimateAsync(o.StrongsGerman(), o.Int("user"));
                if (result.Estimate is null)
                {
                    Console.Error.WriteLine(result.Error);

                    return 1;
                }

                var e = result.Estimate;
                Console.WriteLine($"{e.Entries} entr(ies), {e.Texts} text(s), prompt {e.PromptVersion}");
                Console.WriteLine($"tokens: input {e.EstimatedInputTokens}, output {e.EstimatedOutputTokens} (with 30 % margin), cost {e.EstimatedCostUsd} USD");
                e.Warnings.ForEach(w => Console.WriteLine("warning: " + w));

                return 0;
            }

            case "run" when o.IsStrongsGerman:
            {
                var request = o.StartStrongsGerman();
                var userId = o.Int("user") ?? throw new ArgumentException("--user <maintainer user id> is required");
                if (await NoKeyAsync(services, userId, request.Profile) is { } noKey)
                {
                    Console.Error.WriteLine(noKey);

                    return 1;
                }

                var created = await services.GetRequiredService<StrongsGermanTranslateService>().CreateRunAsync(request, userId);
                if (created.Outcome != StrongsGermanOutcome.Ok)
                {
                    Console.Error.WriteLine(created.Error);

                    return 1;
                }

                return await ExecuteAsync(services, runs, created.RunId);
            }

            case "estimate" when o.IsComposition:
            {
                var result = await services.GetRequiredService<CompositionRunService>().EstimateAsync(o.Composition(), userId: o.Int("user"));
                if (result.Estimate is null)
                {
                    Console.Error.WriteLine(result.Error);

                    return 1;
                }

                var e = result.Estimate;
                Console.WriteLine($"{e.Entries} entr(ies) of ranks {e.FromRank}-{e.ToRank} in {e.Batches} batch(es) of {e.BatchSize}, prompt {e.PromptVersion}");
                Console.WriteLine($"tokens: input {e.EstimatedInputTokens}, output {e.EstimatedOutputTokens} (with 30 % margin), cost {e.EstimatedCostUsd} USD");
                e.Warnings.ForEach(w => Console.WriteLine("warning: " + w));

                return 0;
            }

            case "run" when o.IsComposition:
            {
                var request = o.StartComposition();
                var userId = o.Int("user") ?? throw new ArgumentException("--user <maintainer user id> is required");
                if (await NoKeyAsync(services, userId, request.Profile) is { } noKey)
                {
                    Console.Error.WriteLine(noKey);

                    return 1;
                }

                var created = await services.GetRequiredService<CompositionRunService>().CreateRunAsync(request, userId);
                if (created.Outcome != AgentRunPrepareOutcome.Ok)
                {
                    Console.Error.WriteLine(created.Error);

                    return 1;
                }

                return await ExecuteAsync(services, runs, created.RunId);
            }

            case "estimate":
            {
                var result = await service.EstimateAsync(o.Range(), o.Int("user"));
                if (result.Estimate is null)
                {
                    Console.Error.WriteLine(result.Error);

                    return 1;
                }

                var e = result.Estimate;
                Console.WriteLine($"{e.Packages} package(s), {e.Verses} verse(s) ({e.SkippedVerses} skipped), prefix {e.PrefixTokens} tokens, prompt {e.PromptVersion}");
                Console.WriteLine($"tokens: input {e.EstimatedInputTokens} (cached {e.EstimatedCachedInputTokens}), output {e.EstimatedOutputTokens}, total {e.EstimatedTotalTokens} (with 30 % margin), cost {e.EstimatedCostUsd} USD");
                e.Warnings.ForEach(w => Console.WriteLine("warning: " + w));

                return 0;
            }

            case "run":
            {
                var request = new StartAgentRunRequest
                {
                    Book = o.Range().Book, FromChapter = o.Range().FromChapter, FromVerse = o.Range().FromVerse, ToChapter = o.Range().ToChapter, ToVerse = o.Range().ToVerse,
                    Profile = o.Range().Profile, Model = o.Range().Model, Mode = o.Range().Mode, MaxTokens = o.Long("max-tokens"), MaxCostUsd = o.Decimal("max-cost"),
                };
                var userId = o.Int("user") ?? throw new ArgumentException("--user <maintainer user id> is required");
                if (await NoKeyAsync(services, userId, request.Profile) is { } noKey)
                {
                    Console.Error.WriteLine(noKey);

                    return 1;
                }

                var created = await service.CreateRunAsync(request, userId);
                if (created.Outcome != AgentRunPrepareOutcome.Ok)
                {
                    Console.Error.WriteLine(created.Error);

                    return 1;
                }

                return await ExecuteAsync(services, runs, created.RunId);
            }

            case "resume":
            {
                var id = o.Int("run") ?? throw new ArgumentException("--run <id> is required");
                var userId = o.Int("user") ?? throw new ArgumentException("--user <id of the user whose key pays> is required");
                var profileName = (await runs.GetRunAsync(id))?.Profile;
                if (profileName is not null && await NoKeyAsync(services, userId, profileName) is { } noKey)
                {
                    Console.Error.WriteLine(noKey);

                    return 1;
                }

                var prepared = await service.PrepareResumeAsync(new ResumeAgentRunRequest { RunId = id, MaxTokens = o.Long("max-tokens"), MaxCostUsd = o.Decimal("max-cost") }, userId, activeInProcess: false);
                if (prepared.Outcome != AgentRunPrepareOutcome.Ok)
                {
                    Console.Error.WriteLine(prepared.Error);

                    return 1;
                }

                return await ExecuteAsync(services, runs, id);
            }

            case "list":
                foreach (var r in await runs.ListRunsAsync(20))
                {
                    Console.WriteLine($"#{r.Id} {r.Status,-16} {r.Profile}/{r.Model} {r.FromRefId}-{r.ToRefId} proposed {r.ProposedVerses} tokens {r.InputTokens + r.OutputTokens} cost {r.CostUsd} USD");
                }

                return 0;

            default:
                Console.Error.WriteLine("commands: estimate | run | resume | list (see the comment in Program.cs). Keys: stored key of --user, else AGENTWORKER_API_KEY. --model must be a curated model of the profile.");

                return 2;
        }
    }

    /// <summary>The stop message when neither the stored key of the user nor the env var exists; null when a run can start (or the profile is unknown, the service reports that).</summary>
    private static async Task<string?> NoKeyAsync(IServiceProvider services, int userId, string profileName)
    {
        var profile = AgentProfiles.From(services.GetRequiredService<IConfiguration>()).Find(profileName);
        if (profile is null)
        {
            return null;
        }

        var status = await services.GetRequiredService<IAiKeyResolver>().StatusAsync(userId, profile);

        return status is AiKeyStatus.Missing or AiKeyStatus.StorageDisabled ? EnvFallbackKeyResolver.NoKeyMessage(EnvKeyName, userId, profile.Name) : null;
    }

    private static async Task<int> ExecuteAsync(IServiceProvider services, IAgentRunRepository runs, int runId)
    {
        Console.WriteLine($"run #{runId} started");
        using var cts = new CancellationTokenSource();
        Console.CancelKeyPress += (_, e) =>
        {
            e.Cancel = true;
            cts.Cancel();
        };

        var mode = (await runs.GetRunAsync(runId))?.Mode;
        await RunExecutorAsync(services, mode, runId, cts.Token);
        var run = (await runs.GetRunAsync(runId))!;

        if (mode is AgentModes.VocabForm or AgentModes.VocabRoot or AgentModes.Composition or AgentModes.StrongsGerman or AgentModes.FormGloss or AgentModes.FormFill or AgentModes.SpeakerTag)
        {
            // these modes have no verse counters; the status note holds their counts
            Console.WriteLine($"run #{runId} {run.Status}: tokens in {run.InputTokens} (cached {run.CachedInputTokens}) out {run.OutputTokens}, cost {run.CostUsd} USD");
            if (!string.IsNullOrEmpty(run.StatusNote))
            {
                Console.WriteLine(run.StatusNote);
            }

            return run.Status is AgentRunStatuses.Completed ? 0 : 1;
        }

        Console.WriteLine($"run #{runId} {run.Status}: {run.ProposedVerses} verse(s) proposed ({run.FlaggedVerses} flagged), tokens in {run.InputTokens} (cached {run.CachedInputTokens}) out {run.OutputTokens}, cost {run.CostUsd} USD");
        if (!string.IsNullOrEmpty(run.StatusNote))
        {
            Console.WriteLine(run.StatusNote);
        }

        return run.Status is AgentRunStatuses.Completed ? 0 : 1;
    }

    /// <summary>The executor of a run's mode (the same dispatch as the API's <c>AgentRunManager</c>); the verse modes use <see cref="AgentRunExecutor"/>.</summary>
    private static Task RunExecutorAsync(IServiceProvider services, string? mode, int runId, CancellationToken token) => mode switch
    {
        AgentModes.VocabForm => services.GetRequiredService<VocabFormRunExecutor>().RunAsync(runId, token),
        AgentModes.VocabRoot => services.GetRequiredService<VocabRootRunExecutor>().RunAsync(runId, token),
        AgentModes.Composition => services.GetRequiredService<CompositionRunExecutor>().RunAsync(runId, token),
        AgentModes.StrongsGerman => services.GetRequiredService<StrongsGermanRunExecutor>().RunAsync(runId, token),
        AgentModes.FormGloss => services.GetRequiredService<UnshackledWord.Infrastructure.GrammarForms.Glosses.FormGlossRunExecutor>().RunAsync(runId, token),
        AgentModes.FormFill => services.GetRequiredService<UnshackledWord.Infrastructure.GrammarForms.FormFill.FormFillRunExecutor>().RunAsync(runId, token),
        AgentModes.SpeakerTag => services.GetRequiredService<UnshackledWord.Infrastructure.Speakers.AiRun.SpeakerRunExecutor>().RunAsync(runId, token),
        _ => services.GetRequiredService<AgentRunExecutor>().RunAsync(runId, token),
    };

    static partial void AddLocalSecrets(ConfigurationManager builder);

    private sealed class Options
    {
        private readonly Dictionary<string, string> _values = new(StringComparer.OrdinalIgnoreCase);

        public Options(string[] args)
        {
            Command = args.FirstOrDefault(a => !a.StartsWith("--")) ?? string.Empty;
            for (var i = 0; i < args.Length; i++)
            {
                if (args[i].StartsWith("--"))
                {
                    // A flag without a value (`--include-confirmed`) counts as "true".
                    _values[args[i][2..]] = i + 1 < args.Length && !args[i + 1].StartsWith("--") ? args[i + 1] : "true";
                }
            }
        }

        public string Command { get; }

        public int? Int(string key) => _values.TryGetValue(key, out var v) ? int.Parse(v) : null;

        public long? Long(string key) => _values.TryGetValue(key, out var v) ? long.Parse(v) : null;

        public decimal? Decimal(string key) => _values.TryGetValue(key, out var v) ? decimal.Parse(v, System.Globalization.CultureInfo.InvariantCulture) : null;

        public bool Flag(string key) => _values.TryGetValue(key, out var v) && !v.Equals("false", StringComparison.OrdinalIgnoreCase);

        public bool IsComposition => string.Equals(_values.GetValueOrDefault("mode"), AgentModes.Composition, StringComparison.OrdinalIgnoreCase);

        public bool IsStrongsGerman => string.Equals(_values.GetValueOrDefault("mode"), AgentModes.StrongsGerman, StringComparison.OrdinalIgnoreCase);

        public StrongsGermanRunRangeRequest StrongsGerman() => new()
        {
            Limit = Int("limit"),
            IncludeRejected = Flag("include-rejected"),
            Profile = _values.GetValueOrDefault("profile") ?? throw new ArgumentException("--profile <name> is required"),
            Model = _values.GetValueOrDefault("model"),
        };

        public StartStrongsGermanRunRequest StartStrongsGerman()
        {
            var range = StrongsGerman();

            return new StartStrongsGermanRunRequest
            {
                Limit = range.Limit, IncludeRejected = range.IncludeRejected, Profile = range.Profile, Model = range.Model,
                MaxTokens = Long("max-tokens"), MaxCostUsd = Decimal("max-cost"),
            };
        }

        public CompositionRunRangeRequest Composition() => new()
        {
            Language = _values.GetValueOrDefault("lang") ?? throw new ArgumentException("--lang greek|hebrew|aramaic is required"),
            FromRank = Int("from-rank") ?? 1,
            ToRank = Int("to-rank"),
            Limit = Int("limit"),
            BatchSize = Int("batch-size"),
            Profile = _values.GetValueOrDefault("profile") ?? throw new ArgumentException("--profile <name> is required"),
            Model = _values.GetValueOrDefault("model"),
            IncludeChecked = Flag("include-checked"),
        };

        public StartCompositionRunRequest StartComposition()
        {
            var range = Composition();

            return new StartCompositionRunRequest
            {
                Language = range.Language, FromRank = range.FromRank, ToRank = range.ToRank, Limit = range.Limit, BatchSize = range.BatchSize,
                Profile = range.Profile, Model = range.Model, IncludeChecked = range.IncludeChecked,
                MaxTokens = Long("max-tokens"), MaxCostUsd = Decimal("max-cost"),
            };
        }

        public AgentRunRangeRequest Range()
        {
            var (fromChapter, fromVerse) = Ref(_values.GetValueOrDefault("from") ?? throw new ArgumentException("--from <chapter:verse> is required"));
            var (toChapter, toVerse) = _values.TryGetValue("to", out var to) ? Ref(to) : (fromChapter, fromVerse);

            return new AgentRunRangeRequest
            {
                Book = Int("book") ?? throw new ArgumentException("--book <1..66> is required"),
                FromChapter = fromChapter, FromVerse = fromVerse, ToChapter = toChapter, ToVerse = toVerse,
                Profile = _values.GetValueOrDefault("profile") ?? throw new ArgumentException("--profile <name> is required"),
                Model = _values.GetValueOrDefault("model"),
                Mode = _values.GetValueOrDefault("mode"),
                IncludeConfirmed = Flag("include-confirmed"),
                TextForm = _values.GetValueOrDefault("text-form"),
            };
        }

        private static (int Chapter, int Verse) Ref(string text)
        {
            var parts = text.Split(':');

            return (int.Parse(parts[0]), int.Parse(parts[1]));
        }
    }
}
