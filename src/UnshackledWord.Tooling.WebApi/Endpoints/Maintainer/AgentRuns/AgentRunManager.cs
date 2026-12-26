using System.Collections.Concurrent;
using UnshackledWord.Application.Features.AgentMapping;
using UnshackledWord.Domain.WebApi.Maintainer;

namespace UnshackledWord.Tooling.WebApi.Endpoints.Maintainer.AgentRuns;

/// <summary>
/// Runs agent runs (roadmap 0016.6) in the background of this API process: the same maintainer-job idea as the seed jobs, but state lives in the
/// database (<c>AgentRuns</c>), so a status survives a restart. At startup it validates the provider profiles (a wrong configuration stops the API) and
/// marks runs that were running when the process stopped as <c>failed</c> (resumable). The loop itself is <see cref="AgentRunExecutor"/>.
/// </summary>
public sealed class AgentRunManager : IHostedService
{
    private readonly ConcurrentDictionary<int, Task> _active = new();
    private readonly CancellationTokenSource _shutdown = new();
    private readonly IServiceScopeFactory _scopes;
    private readonly IConfiguration _configuration;
    private readonly ILogger<AgentRunManager> _logger;

    public AgentRunManager(IServiceScopeFactory scopes, IConfiguration configuration, ILogger<AgentRunManager> logger)
    {
        _scopes = scopes;
        _configuration = configuration;
        _logger = logger;
    }

    public bool IsActive(int runId) => _active.ContainsKey(runId);

    /// <summary>Starts the executor for the run in its own scope and returns at once.</summary>
    public bool TryLaunch(int runId)
    {
        var gate = new TaskCompletionSource();
        if (!_active.TryAdd(runId, gate.Task))
        {
            return false;
        }

        _ = Task.Run(async () =>
        {
            try
            {
                using var scope = _scopes.CreateScope();
                var run = await scope.ServiceProvider.GetRequiredService<IAgentRunRepository>().GetRunAsync(runId, CancellationToken.None);

                if (run?.Mode == AgentModes.VocabForm)
                {
                    // Roadmap 0022.13: dictionary forms of vocab entries; start, cancel, resume and status are the ones of every run.
                    await scope.ServiceProvider.GetRequiredService<UnshackledWord.Infrastructure.Vocab.VocabFormRunExecutor>().RunAsync(runId, _shutdown.Token);
                }
                else if (run?.Mode == AgentModes.VocabRoot)
                {
                    // Roadmap 0030.4: roots and stripped prepositions of vocab entries; start, cancel, resume and status are the ones of every run.
                    await scope.ServiceProvider.GetRequiredService<UnshackledWord.Infrastructure.Vocab.VocabRootRunExecutor>().RunAsync(runId, _shutdown.Token);
                }
                else if (run?.Mode == AgentModes.Composition)
                {
                    // Roadmap 0034.9: word composition of Strong's entries; start, cancel, resume and status are the ones of every run.
                    await scope.ServiceProvider.GetRequiredService<UnshackledWord.Infrastructure.Composition.CompositionRunExecutor>().RunAsync(runId, _shutdown.Token);
                }
                else if (run?.Mode == AgentModes.StrongsGerman)
                {
                    // Roadmap 0036.2: German translation of Strong's texts; start, cancel, resume and status are the ones of every run.
                    await scope.ServiceProvider.GetRequiredService<UnshackledWord.Infrastructure.StrongsGerman.StrongsGermanRunExecutor>().RunAsync(runId, _shutdown.Token);
                }
                else if (run?.Mode == AgentModes.FormGloss)
                {
                    // Roadmap 0037.7: German glosses of the Grammatik forms; start, cancel, resume and status are the ones of every run.
                    await scope.ServiceProvider.GetRequiredService<UnshackledWord.Infrastructure.GrammarForms.Glosses.FormGlossRunExecutor>().RunAsync(runId, _shutdown.Token);
                }
                else if (run?.Mode == AgentModes.FormFill)
                {
                    // Roadmap 0037.11: AI proposals for empty slots of the Grammatik tables; start, cancel, resume and status are the ones of every run.
                    await scope.ServiceProvider.GetRequiredService<UnshackledWord.Infrastructure.GrammarForms.FormFill.FormFillRunExecutor>().RunAsync(runId, _shutdown.Token);
                }
                else if (run?.Mode == AgentModes.SpeakerTag)
                {
                    // Roadmap 0041.8b: proposals for who speaks; start, cancel, resume and status are the ones of every run.
                    await scope.ServiceProvider.GetRequiredService<UnshackledWord.Infrastructure.Speakers.AiRun.SpeakerRunExecutor>().RunAsync(runId, _shutdown.Token);
                }
                else
                {
                    await scope.ServiceProvider.GetRequiredService<AgentRunExecutor>().RunAsync(runId, _shutdown.Token);
                }
            }
            catch (Exception e)
            {
                _logger.LogError(e, "Agent run {RunId} ended with an unhandled error", runId);
            }
            finally
            {
                _active.TryRemove(runId, out _);
                gate.TrySetResult();
            }
        });

        return true;
    }

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        var profiles = AgentProfiles.From(_configuration);
        var errors = profiles.Validate();
        if (errors.Count > 0)
        {
            throw new InvalidOperationException("Invalid AgentMapping configuration: " + string.Join(" ", errors));
        }

        // Roadmap 0032.5: runs use the caller's own key; the profile's ApiKey is only the Admin fallback. Names only, never the value.
        foreach (var profile in profiles.Items.Where(p => p.HasOperatorKey))
        {
            _logger.LogInformation("Agent profile '{Profile}' ({Kind}): operator key present (Admin fallback)", profile.Name, profile.Kind);
        }

        try
        {
            using var scope = _scopes.CreateScope();
            var interrupted = await scope.ServiceProvider.GetRequiredService<IAgentRunRepository>().MarkInterruptedRunsAsync("Interrupted by an API restart; resume continues with the verses without a proposal.", cancellationToken);
            if (interrupted > 0)
            {
                _logger.LogWarning("{Count} agent run(s) were running at shutdown and are marked failed (resumable)", interrupted);
            }
        }
        catch (Exception e)
        {
            _logger.LogWarning(e, "Could not mark interrupted agent runs (database not reachable yet?)");
        }
    }

    public async Task StopAsync(CancellationToken cancellationToken)
    {
        await _shutdown.CancelAsync();
        var running = _active.Values.ToArray();
        if (running.Length > 0)
        {
            await Task.WhenAny(Task.WhenAll(running), Task.Delay(TimeSpan.FromSeconds(10), cancellationToken));
        }
    }
}

public static class AgentRunMapper
{
    public static AgentRunDto ToDto(AgentRunRecord r, bool active) => new()
    {
        Id = r.Id,
        Profile = r.Profile,
        Model = r.Model,
        PromptVersion = r.PromptVersion,
        Book = r.BibleBookId,
        FromRefId = r.FromRefId,
        ToRefId = r.ToRefId,
        Mode = r.Mode,
        Scope = ScopeOf(r),
        Status = r.Status,
        StatusNote = r.StatusNote,
        KeyUserId = r.KeyUserId,
        KeySource = r.KeySource,
        KeyUserName = r.KeyUserName,
        CreatedByUserId = r.CreatedByUserId,
        InputTokens = r.InputTokens,
        CachedInputTokens = r.CachedInputTokens,
        OutputTokens = r.OutputTokens,
        CostUsd = r.CostUsd,
        CacheRate = r.InputTokens == 0 ? 0 : Math.Round((double)r.CachedInputTokens / r.InputTokens, 3),
        EstimatedTokens = r.EstimatedTokens,
        EstimatedCostUsd = r.EstimatedCostUsd,
        MaxTokens = r.MaxTokens,
        MaxCostUsd = r.MaxCostUsd,
        CreatedAt = Utc(r.CreatedAt),
        StartedAt = r.StartedAt is { } s ? Utc(s) : null,
        FinishedAt = r.FinishedAt is { } f ? Utc(f) : null,
        Packages = r.Packages,
        PackagesCompleted = r.PackagesCompleted,
        PackagesFailed = r.PackagesFailed,
        ProposedVerses = r.ProposedVerses,
        FlaggedVerses = r.FlaggedVerses,
        OpenProposals = r.OpenProposals,
        Active = active,
    };

    /// <summary>
    /// What <c>BibleBookId</c> means for the non-verse modes, as a key the frontend translates: <c>form-gloss</c> <c>grc</c> or <c>grc/verb</c> (language, part of
    /// speech; <c>forms:</c> before it for form-fill), <c>composition</c> a language code, <c>vocab-form</c>/<c>vocab-root</c> <c>course:ID</c>; <c>speakers</c> or <c>speakers:book</c> for speaker-tag; null for verse modes and <c>strongs-german</c>.
    /// </summary>
    public static string? ScopeOf(AgentRunRecord r)
    {
        switch (r.Mode)
        {
            case AgentModes.FormGloss or AgentModes.FormFill:
                var selection = UnshackledWord.Application.Features.GrammarForms.Glosses.FormGlossSelection.Decode(r.BibleBookId);
                var scope = selection is null ? null : selection.PartOfSpeech is null ? selection.Language : $"{selection.Language}/{selection.PartOfSpeech}";

                // form-fill runs carry the prefix "forms:" so the list shows "Formen · Griechisch · Verb" (roadmap 0037.11f)
                return r.Mode == AgentModes.FormFill && scope is not null ? $"forms:{scope}" : scope;
            case AgentModes.Composition:
                return UnshackledWord.Infrastructure.Composition.CompositionRunService.LanguageName(r.BibleBookId) switch
                {
                    "greek" => "grc",
                    "aramaic" => "arc",
                    _ => "hbo",
                };
            case AgentModes.SpeakerTag:
                // "speakers" for the whole Bible, else "speakers:<book>"; the selection is in the report (roadmap 0041.8b)
                return r.BibleBookId == 0 ? "speakers" : $"speakers:{r.BibleBookId}";
            case AgentModes.VocabForm or AgentModes.VocabRoot:
                return $"course:{r.BibleBookId}";
            default:
                return null;
        }
    }

    private static DateTimeOffset Utc(DateTime value) => new(DateTime.SpecifyKind(value, DateTimeKind.Utc));
}
