using ReelCabin.Core.Tests.Support;

namespace ReelCabin.Core.Tests.Corpus;

/// <summary>
/// Not part of a normal run. With REELCABIN_RECORD=1 and REELCABIN_TMDB_KEY set, identifies the whole
/// corpus against the live TMDB API, saves every response to Fixtures/tmdb/ in the source tree, and writes
/// Corpus/expected-identification.draft.json for the owner to review.
/// <code>
/// $env:REELCABIN_RECORD = "1"; $env:REELCABIN_TMDB_KEY = "(the key)"
/// dotnet test --project tests/ReelCabin.Core.Tests -- --filter-trait "Category=Record"
/// </code>
/// </summary>
[Trait("Category", "Record")]
public class RecordFixturesTests
{
    [Fact]
    public async Task RecordCorpus_WritesFixturesAndDraftReference()
    {
        Assert.SkipUnless(
            Environment.GetEnvironmentVariable(FixtureHandler.RecordVariable) == "1",
            $"Recording is off: set {FixtureHandler.RecordVariable}=1 and {FixtureHandler.KeyVariable} to run it.");
        var key = FixtureHandler.EnvironmentKey;
        Assert.False(string.IsNullOrWhiteSpace(key), $"{FixtureHandler.KeyVariable} is not set.");

        using var handler = FixtureHandler.FromEnvironment();
        Assert.True(handler.IsRecording);

        var items = await CorpusPipeline.IdentifyAsync(handler, key, TimeProvider.System, TestContext.Current.CancellationToken);

        Directory.CreateDirectory(SourceTree.CorpusDirectory);
        ReferenceFile.Write(ReferenceFile.DraftPath, items);
        Assert.NotEmpty(items);
        Assert.NotEmpty(handler.Recorded);
    }
}
