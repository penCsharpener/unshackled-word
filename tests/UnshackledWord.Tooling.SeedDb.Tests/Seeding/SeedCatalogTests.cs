using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using UnshackledWord.Domain.WebApi.Admin;
using UnshackledWord.Seeding.Catalog;
using UnshackledWord.Tooling.SeedDb.Extensions;

namespace UnshackledWord.Tooling.SeedDb.Tests.Seeding;

public class SeedCatalogTests
{
    [Fact]
    public void Has_37_steps_with_unique_keys()
    {
        SeedCatalog.Steps.Count.ShouldBe(37);
        SeedCatalog.Steps.Select(s => s.Key).Distinct().Count().ShouldBe(37);
        SeedCatalog.Steps.ShouldAllBe(s => SetupGroups.All.Contains(s.Group));
    }

    [Fact]
    public void Every_group_is_wired()
    {
        SeedCatalog.Steps.Select(s => s.Group).Distinct().ShouldBe(SetupGroups.All, ignoreOrder: true);
        SeedCatalog.Steps.ShouldAllBe(s => s.Wired);
    }

    [Fact]
    public void The_derived_group_has_library_runners_and_only_speaker_steps_places_composition_macula_and_stats_views_are_rerunnable()
    {
        var steps = SeedCatalog.Steps.Where(s => s.Group == SetupGroups.Derived).ToList();
        steps.Select(s => s.Key).ShouldBe(["verse-similarity", "strongs-links", "grammar-forms", "strongs-composition", "stats-views"]);
        steps.ShouldAllBe(s => s.Runner != null && s.Runner.Namespace == "UnshackledWord.Seeding.Derived");
        SeedCatalog.Steps.Where(s => s.Rerunnable).Select(s => s.Key).ShouldBe(["speakers", "speaker-source", "place-locations", "strongs-composition", "macula", "stats-views"]);
        SeedCatalog.Find("stats-views")!.Tables.Select(t => t.Name).ShouldBe(["DqWordFacts", "StatsStrongsRenderings", "StatsStrongs", "StatsGermanLemma", "StatsGermanForms", "StatsVocabRenderings"]);
    }

    // it once listed StepStrongsLexicon, which step-strongs fills: setup showed it done and never imported the names
    [Fact]
    public void Step_lexicon_counts_the_person_and_place_tables_it_fills() =>
        SeedCatalog.Find("step-lexicon")!.Tables.Select(t => t.Name)
            .ShouldBe(["StepPersonLexicon", "StepPersonLexiconRelations", "StepPlaceLexicon", "StepOtherLexicon", "StepNameForms"]);

    [Fact]
    public void Step_steps_are_downloads_from_github_with_a_library_runner()
    {
        var steps = SeedCatalog.Steps.Where(s => s.Group == SetupGroups.Step).ToList();
        steps.Count.ShouldBe(6);
        foreach (var step in steps)
        {
            step.Source.ShouldBe(SetupSources.Download, step.Key);
            step.SourceHost.ShouldBe("github.com", step.Key);
            step.Runner.ShouldNotBeNull(step.Key);
            step.Runner!.Namespace!.StartsWith("UnshackledWord.Seeding.StepBible").ShouldBeTrue(step.Key);
        }
    }

    [Fact]
    public void Every_requires_key_exists_and_comes_earlier()
    {
        var seen = new HashSet<string>();
        foreach (var step in SeedCatalog.Steps)
        {
            foreach (var required in step.Requires)
            {
                seen.ShouldContain(required, $"{step.Key} requires {required}, which must exist earlier in the catalog");
            }

            seen.Add(step.Key);
        }
    }

    [Fact]
    public void Every_runner_type_is_registered_in_DI()
    {
        var services = new ServiceCollection();
        services.AddSeedDbServices(new ConfigurationBuilder().Build());

        foreach (var step in SeedCatalog.Steps)
        {
            var runner = step.Runner;
            if (runner is null)
            {
                // the read-only row
                step.Key.ShouldBe("books");
                continue;
            }

            services.Any(d => d.ServiceType == runner).ShouldBeTrue($"{runner.Name} of step {step.Key} is not registered");
        }
    }

    [Fact]
    public void Wired_steps_have_a_runner_in_the_library_unless_read_only()
    {
        foreach (var step in SeedCatalog.Steps.Where(s => s.Wired && s.Runnable))
        {
            step.Runner.ShouldNotBeNull(step.Key);
        }
    }

    [Fact]
    public void The_cli_runs_the_runners_in_catalog_order()
    {
        SeedCatalog.Steps.Where(s => s.Runner is not null).Count().ShouldBe(36);
        SeedCatalog.Steps.Where(s => s.Runner is null).Select(s => s.Key).ShouldBe(["books"]);
    }

    [Fact]
    public void Other_steps_have_a_library_runner_and_only_sbl_is_resumable()
    {
        var steps = SeedCatalog.Steps.Where(s => s.Group == SetupGroups.Other).ToList();
        steps.Count.ShouldBe(21);
        foreach (var step in steps)
        {
            step.Runner.ShouldNotBeNull(step.Key);
            step.Runner!.Namespace!.StartsWith("UnshackledWord.Seeding.").ShouldBeTrue(step.Key);
        }

        steps.Where(s => s.Resumable).Select(s => s.Key).ShouldBe(["sbl", "lxx-tags", "composition-seed", "speakers", "speaker-source", "place-locations", "speaker-tags-seed", "strongs-german-seed", "grammar-additions-seed", "grammar-glosses-seed", "color-layers-seed", "revision-seed"], ignoreOrder: true);
        steps.Where(s => s.Note is not null).Select(s => s.Key).ShouldBe(["tsk-curation", "print-layouts-seed", "lxx-tags", "composition-seed", "speaker-tags-seed", "strongs-german-seed", "grammar-additions-seed", "grammar-glosses-seed", "color-layers-seed", "revision-seed"], ignoreOrder: true);
    }

    [Fact]
    public void Only_macula_is_optional_and_a_default_run_skips_it()
    {
        SeedCatalog.Steps.Where(s => s.Optional).Select(s => s.Key).ShouldBe(["macula"]);
        SeedCatalog.Find("macula")!.Tables.Select(t => t.Name).ShouldBe(["MaculaGreekTokens", "MaculaHebrewTokens"]);
    }
}
