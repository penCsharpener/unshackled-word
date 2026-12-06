using UnshackledWord.Domain.WebApi.Maintainer;
using UnshackledWord.Infrastructure.Vocab;
using UnshackledWord.Tooling.WebApi.Endpoints.Maintainer.CompositionRuns;
using UnshackledWord.Tooling.WebApi.Endpoints.Maintainer.VocabFormRuns;
using UnshackledWord.Tooling.WebApi.Endpoints.Maintainer.VocabRootRuns;

namespace UnshackledWord.Tooling.WebApi.Tests;

/// <summary>The vocab agent runs (form 0022.13, root 0030.4): limit optional (1..2000), batch size optional (1..200, default 25).</summary>
public class VocabAgentRunValidatorTests
{
    [Theory]
    [InlineData(null, null, true)]
    [InlineData(1, 1, true)]
    [InlineData(2000, 200, true)]
    [InlineData(0, null, false)]
    [InlineData(2001, null, false)]
    [InlineData(null, 0, false)]
    [InlineData(null, 201, false)]
    public void FormRun_LimitAndBatchSize_Validate(int? limit, int? batchSize, bool valid) =>
        new VocabFormRunRangeValidator()
            .Validate(new VocabFormRunRangeRequest { Course = "nt-greek", FromRank = 1, ToRank = 400, Limit = limit, BatchSize = batchSize, Profile = "p" })
            .IsValid.ShouldBe(valid);

    [Theory]
    [InlineData(null, null, true)]
    [InlineData(1, 1, true)]
    [InlineData(2000, 200, true)]
    [InlineData(0, null, false)]
    [InlineData(2001, null, false)]
    [InlineData(null, 0, false)]
    [InlineData(null, 201, false)]
    public void RootRun_LimitAndBatchSize_Validate(int? limit, int? batchSize, bool valid) =>
        new VocabRootRunRangeValidator()
            .Validate(new VocabRootRunRangeRequest { Course = "nt-greek", FromRank = 1, ToRank = 400, Limit = limit, BatchSize = batchSize, Profile = "p" })
            .IsValid.ShouldBe(valid);

    [Fact]
    public void Limit_Omitted_CoversUpToMaxLimit()
    {
        VocabFormRunService.EffectiveLimit(null).ShouldBe(VocabFormRunService.MaxLimit);
        VocabFormRunService.EffectiveLimit(300).ShouldBe(300);
        VocabRootRunService.EffectiveLimit(null).ShouldBe(VocabRootRunService.MaxLimit);
        VocabRootRunService.EffectiveLimit(300).ShouldBe(300);
    }

    [Theory]
    [InlineData(null, 25)]
    [InlineData(0, 25)]
    [InlineData(201, 25)]
    [InlineData(1, 1)]
    [InlineData(100, 100)]
    [InlineData(200, 200)]
    public void BatchSize_FallsBackTo25(int? stored, int effective)
    {
        VocabFormRunExecutor.EffectiveBatchSize(stored).ShouldBe(effective);
        VocabRootRunExecutor.EffectiveBatchSize(stored).ShouldBe(effective);
    }
}

/// <summary>The composition agent run (roadmap 0034.9): language, rank range, limit (1..2000) and batch size (1..200).</summary>
public class CompositionRunValidatorTests
{
    private static CompositionRunRangeRequest Request(string language = "greek", int from = 1, int? to = 50, int? limit = null, int? batch = null) =>
        new() { Language = language, FromRank = from, ToRank = to, Limit = limit, BatchSize = batch, Profile = "p" };

    [Theory]
    [InlineData("greek", true)]
    [InlineData("hebrew", true)]
    [InlineData("aramaic", true)]
    [InlineData("latin", false)]
    [InlineData("", false)]
    public void Language_MustBeGreekHebrewOrAramaic(string language, bool valid) =>
        new CompositionRunRangeValidator().Validate(Request(language)).IsValid.ShouldBe(valid);

    [Theory]
    [InlineData(1, 50, true)]
    [InlineData(1, null, true)]
    [InlineData(0, 50, false)]
    [InlineData(10, 9, false)]
    public void RankRange_MustBeOrdered(int from, int? to, bool valid) =>
        new CompositionRunRangeValidator().Validate(Request(from: from, to: to)).IsValid.ShouldBe(valid);

    [Theory]
    [InlineData(null, null, true)]
    [InlineData(2000, 200, true)]
    [InlineData(0, null, false)]
    [InlineData(2001, null, false)]
    [InlineData(null, 0, false)]
    [InlineData(null, 201, false)]
    public void LimitAndBatchSize_Validate(int? limit, int? batch, bool valid) =>
        new CompositionRunRangeValidator().Validate(Request(limit: limit, batch: batch)).IsValid.ShouldBe(valid);
}
