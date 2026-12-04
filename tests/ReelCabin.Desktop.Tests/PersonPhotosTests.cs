using ReelCabin.Core.Activity;
using ReelCabin.Core.Metadata;
using ReelCabin.Desktop.ViewModels;

namespace ReelCabin.Desktop.Tests;

public sealed class PersonPhotosTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "reelcabin-photos-" + Guid.NewGuid().ToString("N"));
    private readonly List<(string Path, int Width)> _fetched = [];
    private readonly List<string> _messages = [];
    private Func<Task<byte[]?>> _pick = () => Task.FromResult<byte[]?>(null);
    private readonly PersonPhotos _photos;

    public PersonPhotosTests()
    {
        var loader = new PosterLoader((path, width, _) =>
        {
            _fetched.Add((path, width));
            return Task.FromResult<string?>(path == "/gone.jpg" ? null : "cache" + path);
        });
        _photos = new PersonPhotos(loader, new PersonPictures(_dir), () => _pick(), m =>
        {
            _messages.Add(m);
            return Task.CompletedTask;
        }, new ActivityHub());
    }

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true);
    }

    private PersonPhoto Photo(string? profile, int id = 1158) => new(id, "Al Pacino", profile, _photos);

    [Fact]
    public async Task AnActorsPhoto_IsFetchedAtProfileWidth_OnTheFirstHoverOnly()
    {
        var photo = Photo("/al.jpg");
        Assert.Same(photo, photo.Tip);

        await photo.Load();
        await photo.Load();

        Assert.Equal("cache/al.jpg", photo.LocalPath);
        Assert.Equal([("/al.jpg", PosterLoader.ProfileWidth)], _fetched);
    }

    [Fact]
    public void TheCastUnderADescription_CarriesEachActorsPhoto()
    {
        var block = new TitleFactsBlock(null, _photos);
        block.ShowFacts(949, TitleKind.Movie, new TitleFacts(["Crime"], [], []));
        block.ShowCast(949, TitleKind.Movie,
            [new CastMember(1158, "Al Pacino", "Vincent Hanna", null, "/al.jpg"), new CastMember(2, "Nobody")]);

        Assert.Null(block.Genres.Single().Photo);
        Assert.NotNull(block.Cast[0].Photo!.Tip);
        Assert.Null(block.Cast[1].Photo!.Tip);
    }

    [Fact]
    public async Task NoPhoto_OpensNoEmptyCard()
    {
        Assert.Null(Photo(null).Tip);

        var gone = Photo("/gone.jpg");
        await gone.Load();
        Assert.Null(gone.Tip);
    }

    [Fact]
    public async Task AChosenPicture_ShowsForThatPersonEverywhere_AndResetBringsBackTheSourcesPhoto()
    {
        _pick = () => Task.FromResult<byte[]?>([1, 2, 3]);
        var here = Photo("/al.jpg");
        await here.Load();

        await here.Menu().Single(e => e.Header == PersonPhoto.ChangeEntry).Run!();
        await here.Load();
        var elsewhere = Photo(null);
        await elsewhere.Load();

        Assert.StartsWith(_dir, here.LocalPath);
        Assert.Equal(here.LocalPath, elsewhere.LocalPath);
        Assert.Same(elsewhere, elsewhere.Tip);
        Assert.Equal([PersonPhoto.ChangeEntry, PersonPhoto.ResetEntry], here.Menu().Select(e => e.Header));
        Assert.Null(Photo(null, id: 500).Tip); // someone else

        await here.Menu().Single(e => e.Header == PersonPhoto.ResetEntry).Run!();
        await here.Load();

        Assert.Equal("cache/al.jpg", here.LocalPath);
        Assert.Equal([PersonPhoto.ChangeEntry], here.Menu().Select(e => e.Header));
    }

    [Fact]
    public async Task AFileThatIsNoPicture_IsSaidSo_AndChangesNothing()
    {
        _pick = () => throw new InvalidDataException("That file isn't a picture.");
        var photo = Photo("/al.jpg");

        await photo.Menu().Single().Run!();

        Assert.Equal(["That file isn't a picture."], _messages);
        Assert.False(photo.HasChosen);
    }
}
