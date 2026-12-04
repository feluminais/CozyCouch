using ReelCabin.Core.Metadata;

namespace ReelCabin.Core.Tests.Metadata;

public sealed class PersonPicturesTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "reelcabin-people-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true);
    }

    private PersonPictures Pictures => new(_dir);

    [Fact]
    public void NothingChosen_ListsNoOne_EvenBeforeTheFolderExists()
    {
        Assert.Empty(Pictures.All());
    }

    [Fact]
    public void APicture_IsKeptPerPerson_UnderANewNameEachTime()
    {
        var first = Pictures.Save(1158, [1, 2, 3]);
        var second = Pictures.Save(1158, [4, 5]);
        Pictures.Save(-77, [6]); // an OMDb name's made-up id

        Assert.NotEqual(first, second);
        Assert.False(File.Exists(first));
        Assert.Equal([4, 5], File.ReadAllBytes(second));
        Assert.Equal(new Dictionary<int, string> { [1158] = second, [-77] = Pictures.All()[-77] }, Pictures.All());
    }

    [Fact]
    public void Delete_GoesBackToNoPicture()
    {
        Pictures.Save(1158, [1]);
        Pictures.Save(11, [2]);

        Pictures.Delete(1158);
        Pictures.Delete(5); // none chosen: nothing to do

        Assert.Equal([11], Pictures.All().Keys);
    }

    [Fact]
    public void OtherFiles_InTheFolder_AreNoOnesPicture()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllBytes(Path.Combine(_dir, "person.png"), [1]);
        File.WriteAllBytes(Path.Combine(_dir, "personx_1.png"), [1]);

        Assert.Empty(Pictures.All());
    }
}
