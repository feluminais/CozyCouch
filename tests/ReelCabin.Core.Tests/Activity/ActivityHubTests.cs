using ReelCabin.Core.Activity;
using ReelCabin.Core.Tests.Support;

namespace ReelCabin.Core.Tests.Activity;

public class ActivityHubTests
{
    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;

        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
    }

    [Fact]
    public void ActivityHub_RaisesStatusChanged_OnEachSetter()
    {
        var hub = new ActivityHub();
        var raised = new List<StatusSnapshot>();
        hub.StatusChanged += raised.Add;

        hub.BeginScan(1, "Movies");
        hub.ReportScan(1, 3, 10);
        hub.SetPendingIdentification(7);
        hub.SetOnline(true);
        hub.SetKeyState(KeyState.Ok);
        hub.SetPlayer("MPC-HC");
        hub.SetUnavailableFolders(["G:\\Shows"]);

        Assert.Equal(7, raised.Count);
        var current = hub.Current;
        Assert.Equal("Movies", current.ScanFolder);
        Assert.Equal(3, current.ScanDone);
        Assert.Equal(10, current.ScanTotal);
        Assert.Equal(7, current.PendingIdentification);
        Assert.True(current.Online);
        Assert.Equal(KeyState.Ok, current.KeyState);
        Assert.Equal("MPC-HC", current.PlayerName);
        Assert.Equal(["G:\\Shows"], current.UnavailableFolders);
        Assert.Same(current, raised[^1]);
    }

    [Fact]
    public void ActivityHub_DoesNotRaise_WhenValueIsUnchanged()
    {
        var hub = new ActivityHub();
        hub.SetOnline(true);
        hub.SetUnavailableFolders(["A"]);
        var count = 0;
        hub.StatusChanged += _ => count++;

        hub.SetOnline(true);
        hub.SetUnavailableFolders(["A"]);
        hub.EndScan(1); // nothing was scanning

        Assert.Equal(0, count);
    }

    [Fact]
    public void FolderScan_IsTrackedByFolderId_NotByName()
    {
        var hub = new ActivityHub();

        hub.BeginScan(1, "Movies"); // D:\Movies
        hub.ReportScan(1, 120, 810);
        using var waiting = hub.QueueScan(2); // E:\Movies, behind it

        Assert.Equal(new FolderScan(FolderScanState.Scanning, 120, 810), hub.Current.ScanOf(1));
        Assert.Equal(new FolderScan(FolderScanState.Waiting, 0, 0), hub.Current.ScanOf(2));
        Assert.Null(hub.Current.ScanOf(3));
        Assert.Equal("Movies", hub.Current.ScanFolder);
        Assert.Equal(120, hub.Current.ScanDone);
        Assert.Equal(810, hub.Current.ScanTotal);
    }

    [Fact]
    public void FolderScan_StartsWithAnUnknownTotal_AndEndsIdle()
    {
        var hub = new ActivityHub();

        hub.BeginScan(1, "Movies");
        Assert.Equal(new FolderScan(FolderScanState.Scanning, 0, 0), hub.Current.ScanOf(1));
        Assert.True(hub.Current.IsScanning);

        hub.EndScan(1);
        Assert.Null(hub.Current.ScanOf(1));
        Assert.Empty(hub.Current.FolderScans);
        Assert.False(hub.Current.IsScanning);
        Assert.Null(hub.Current.ScanFolder);
        Assert.Equal(0, hub.Current.ScanDone);
        Assert.Equal(0, hub.Current.ScanTotal);
    }

    [Fact]
    public void QueuedScan_WaitsUntilItsScanStarts_AndStaysQueuedUntilDisposed()
    {
        var hub = new ActivityHub();

        var queued = hub.QueueScan(1);
        Assert.Equal(FolderScanState.Waiting, hub.Current.ScanOf(1)?.State);
        Assert.False(hub.Current.IsScanning); // waiting is not scanning

        hub.BeginScan(1, "Movies");
        Assert.Equal(FolderScanState.Scanning, hub.Current.ScanOf(1)?.State); // running wins over queued
        hub.EndScan(1);
        Assert.Equal(FolderScanState.Waiting, hub.Current.ScanOf(1)?.State); // its caller has not let go yet

        queued.Dispose();
        Assert.Null(hub.Current.ScanOf(1));
        queued.Dispose(); // twice is fine
        Assert.Null(hub.Current.ScanOf(1));
    }

    [Fact]
    public void QueuedScan_ThatNeverRan_IsDroppedWhenDisposed()
    {
        var hub = new ActivityHub();
        var first = hub.QueueScan(1);
        var second = hub.QueueScan(1); // queued again, as a rescan of a folder that has not started would be

        first.Dispose();
        Assert.Equal(FolderScanState.Waiting, hub.Current.ScanOf(1)?.State);
        second.Dispose();
        Assert.Null(hub.Current.ScanOf(1));
    }

    [Fact]
    public void StatusBarFields_FollowTheLatestRunningScan_WhenScansOverlap()
    {
        var hub = new ActivityHub();

        hub.BeginScan(1, "Movies");
        hub.ReportScan(1, 25, 100);
        hub.BeginScan(2, "Shows");
        hub.ReportScan(2, 5, 40);
        Assert.Equal(("Shows", 5, 40), (hub.Current.ScanFolder, hub.Current.ScanDone, hub.Current.ScanTotal));

        hub.EndScan(2);
        Assert.Equal(("Movies", 25, 100), (hub.Current.ScanFolder, hub.Current.ScanDone, hub.Current.ScanTotal));
        hub.ReportScan(1, 50, 100);
        Assert.Equal(("Movies", 50, 100), (hub.Current.ScanFolder, hub.Current.ScanDone, hub.Current.ScanTotal));
    }

    [Fact]
    public void ReportScan_ForAFolderThatIsNotScanning_ChangesNothing()
    {
        var hub = new ActivityHub();
        var count = 0;
        hub.StatusChanged += _ => count++;

        hub.ReportScan(1, 3, 10);
        hub.BeginScan(2, "Movies");
        hub.ReportScan(2, 3, 10);
        hub.ReportScan(2, 3, 10); // the same numbers again

        Assert.Null(hub.Current.ScanOf(1));
        Assert.Equal(2, count);
    }

    [Fact]
    public void ActivityHub_KeepsLast200()
    {
        var hub = new ActivityHub();

        for (var i = 0; i < 250; i++) hub.Log(ActivityLevel.Info, $"msg {i}");

        var recent = hub.Recent;
        Assert.Equal(200, recent.Count);
        Assert.Equal("msg 50", recent[0].Message);
        Assert.Equal("msg 249", recent[^1].Message);
    }

    [Fact]
    public void Log_WithAKeyAlreadyListed_ReplacesThatEntryWhereItStands()
    {
        var clock = new FakeClock();
        var hub = new ActivityHub(clock);
        var logged = new List<ActivityEntry>();
        var replaced = new List<(ActivityEntry Old, ActivityEntry New)>();
        hub.EntryLogged += logged.Add;
        hub.EntryReplaced += (old, entry) => replaced.Add((old, entry));
        ActivityLink[] links = [new("Go to show", "title:7")];

        hub.Log(ActivityLevel.Warning, "60 ratings missing", "hint", "missing:7", links);
        var first = hub.Recent[0];
        hub.Log(ActivityLevel.Info, "between");
        clock.Advance(TimeSpan.FromHours(1));
        hub.Log(ActivityLevel.Warning, "59 ratings missing", "hint", "missing:7", links);

        Assert.Equal(["59 ratings missing", "between"], hub.Recent.Select(e => e.Message));
        Assert.Equal(first.At, hub.Recent[0].At);
        Assert.Equal(links, hub.Recent[0].Links);
        Assert.Same(hub.Recent[0], hub.Find("missing:7"));
        Assert.Equal(2, logged.Count);
        var change = Assert.Single(replaced);
        Assert.Same(first, change.Old);
        Assert.Same(hub.Recent[0], change.New);
    }

    [Fact]
    public void Log_WithTheSameKeyAndText_ChangesNothing_HoweverManyThreadsSayIt()
    {
        var hub = new ActivityHub();
        var events = 0;
        hub.EntryLogged += _ => Interlocked.Increment(ref events);
        hub.EntryReplaced += (_, _) => Interlocked.Increment(ref events);
        ActivityLink[] links = [new("Go to show", "title:7")];

        Parallel.For(0, 20, _ => hub.Log(ActivityLevel.Warning, "60 ratings missing", "hint", "missing:7", [.. links]));
        hub.Log(ActivityLevel.Warning, "60 ratings missing", "hint", "missing:8");

        Assert.Equal(2, events);
        Assert.Equal(2, hub.Recent.Count);
    }

    [Fact]
    public void Resolve_TakesTheKeyedEntryOut_AndTheKeyCanBeLoggedAgain()
    {
        var hub = new ActivityHub();
        var resolved = new List<ActivityEntry>();
        hub.EntryResolved += resolved.Add;
        hub.Log(ActivityLevel.Warning, "plain");
        hub.Log(ActivityLevel.Warning, "keyed", key: "k");
        var keyed = hub.Recent[1];

        Assert.True(hub.Resolve("k"));
        Assert.False(hub.Resolve("k"));
        Assert.False(hub.Resolve("never logged"));

        Assert.Same(keyed, Assert.Single(resolved));
        Assert.Equal(["plain"], hub.Recent.Select(e => e.Message));
        Assert.Null(hub.Find("k"));

        hub.Log(ActivityLevel.Warning, "keyed again", key: "k");
        Assert.Equal(["plain", "keyed again"], hub.Recent.Select(e => e.Message));
    }

    [Fact]
    public void AKeyedEntryPushedOutByNewerOnes_FreesItsKey()
    {
        var hub = new ActivityHub();
        hub.Log(ActivityLevel.Warning, "old", key: "k");
        for (var i = 0; i < ActivityHub.MaxEntries; i++) hub.Log(ActivityLevel.Info, $"msg {i}");

        Assert.Null(hub.Find("k"));
        Assert.False(hub.Resolve("k"));

        hub.Log(ActivityLevel.Warning, "new", key: "k");
        Assert.Equal("new", hub.Recent[^1].Message);
        Assert.Equal(ActivityHub.MaxEntries, hub.Recent.Count);
    }

    [Fact]
    public void ActivityHub_Log_UsesTimeProviderAndKeepsHint()
    {
        var utc = new DateTimeOffset(2026, 3, 4, 5, 6, 7, TimeSpan.Zero);
        var hub = new ActivityHub(new FixedTimeProvider(utc));

        hub.Log(ActivityLevel.Warning, "TMDB is unreachable", "Check your connection");

        var entry = Assert.Single(hub.Recent);
        Assert.Equal(ActivityLevel.Warning, entry.Level);
        Assert.Equal("TMDB is unreachable", entry.Message);
        Assert.Equal("Check your connection", entry.Hint);
        Assert.Equal(utc.DateTime, entry.At);
    }

    [Fact]
    public void FailedScans_KeepTheFolderIds_SoTwoFoldersWithOneNameAreTold()
    {
        var hub = new ActivityHub();
        var raised = 0;
        hub.StatusChanged += _ => raised++;

        hub.SetFailedScans(["Movies"], [1]);
        hub.SetFailedScans(["Movies"], [1]);
        Assert.Equal(1, raised);
        Assert.Equal([1], hub.Current.FailedScanIds);

        hub.SetFailedScans(["Movies"], [2]); // same name, the other folder
        Assert.Equal(2, raised);
        Assert.Equal([2], hub.Current.FailedScanIds);
    }

    [Fact]
    public void QueueScan_WhoseSubscriberThrows_LeavesNothingQueued()
    {
        var hub = new ActivityHub();
        var throwing = true;
        hub.StatusChanged += _ =>
        {
            if (throwing) throw new InvalidOperationException("subscriber broke");
        };

        Assert.Throws<InvalidOperationException>(() => hub.QueueScan(1));

        throwing = false;
        Assert.Null(hub.Current.ScanOf(1));
    }

    [Fact]
    public void ActivityHub_TracksLibraryErrorAndFailedScans()
    {
        var hub = new ActivityHub();
        var raised = 0;
        hub.StatusChanged += _ => raised++;

        hub.SetLibraryError("Close other programs using library.db");
        hub.SetFailedScans(["Movies"]);
        hub.SetLibraryError("Close other programs using library.db");
        hub.SetFailedScans(["Movies"]);

        Assert.Equal(2, raised);
        Assert.Equal("Close other programs using library.db", hub.Current.LibraryError);
        Assert.Equal(["Movies"], hub.Current.FailedScans);

        hub.SetLibraryError(null);
        hub.SetFailedScans([]);
        Assert.Null(hub.Current.LibraryError);
        Assert.Empty(hub.Current.FailedScans);
    }

    [Fact]
    public void ActivityHub_RaisesEntryLogged_OutsideItsLock()
    {
        var hub = new ActivityHub();
        var raised = new List<ActivityEntry>();
        IReadOnlyList<ActivityEntry>? seenInHandler = null;
        hub.EntryLogged += entry =>
        {
            raised.Add(entry);
            // Reading the hub from another thread inside the handler would deadlock if the lock were still held.
            seenInHandler = Task.Run(() => hub.Recent).Wait(TimeSpan.FromSeconds(5)) ? hub.Recent : null;
        };

        hub.Log(ActivityLevel.Error, "Folder unavailable: Shows", "Connect the drive");

        var entry = Assert.Single(raised);
        Assert.Equal("Folder unavailable: Shows", entry.Message);
        Assert.Equal("Connect the drive", entry.Hint);
        Assert.NotNull(seenInHandler);
        Assert.Same(entry, Assert.Single(seenInHandler));
    }
}
