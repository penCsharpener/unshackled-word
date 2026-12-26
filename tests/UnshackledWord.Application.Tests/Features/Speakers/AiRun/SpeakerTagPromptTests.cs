using System.Text.RegularExpressions;
using UnshackledWord.Application.Features.AgentMapping;
using UnshackledWord.Application.Tests.Features.AgentMapping;
using UnshackledWord.Application.Features.Speakers.AiRun;

namespace UnshackledWord.Application.Tests.Features.Speakers.AiRun;

public class SpeakerTagPromptTests
{
    private static AgentPrompt Prompt() =>
        new AgentPromptProvider(AgentPromptProvider.ResolveDirectory(new TestConfiguration(new Dictionary<string, string?>())))
            .Get(AgentPromptProvider.SpeakerTagLanguage);

    [Fact]
    public void The_prefix_holds_the_schema_and_nothing_volatile()
    {
        var prompt = Prompt();

        prompt.Version.ShouldBe("speaker-tag-v1");
        prompt.StaticPrefix.ShouldContain(AgentAnswerSchema.SpeakerTagJson);
        prompt.StaticPrefix.ShouldNotContain(AgentAnswerSchema.Placeholder);
        prompt.StaticPrefix.ShouldNotMatch(@"\b20\d\d-\d\d-\d\d\b", "no dates in the cached prefix");
        prompt.StaticPrefix.ShouldBe(Prompt().StaticPrefix);
    }

    [Fact]
    public void The_example_verses_are_the_prompt_verses()
    {
        // the verses asked in the examples, with their book
        var examples = new Dictionary<string, int> { ["6,12"] = 7, ["6,13"] = 7, ["8,2"] = 40, ["4,15"] = 43 };
        var references = Regex.Matches(Prompt().StaticPrefix, "\"v\":\"(\\d+,\\d+)\"").Select(m => m.Groups[1].Value).ToList();

        references.Select(v => examples[v] * 1_000_000 + int.Parse(v.Split(',')[0]) * 1000 + int.Parse(v.Split(',')[1]))
            .ShouldBe(SpeakerCalibrationSet.PromptVerses);
    }
}
