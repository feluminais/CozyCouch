using CommunityToolkit.Mvvm.ComponentModel;
using ReelCabin.Core.Players;
using ReelCabin.Core.Players.MediaControls;

namespace ReelCabin.Desktop.ViewModels;

/// <summary>The pages of the guide.</summary>
public enum GuidePage
{
    Overview,
    Keys,
    Folders,
    Home,
    Browse,
    Collections,
    Watchlist,
    Search,
    Matching,
    Review,
    FixMatch,
    EpisodeRatings,
    NotMedia,
    Players,
    Progress,
    Share,
    SharingSafety,
    Join,
    Settings,
}

/// <summary>What the guide shows for one page.</summary>
public abstract record GuideTopic(GuidePage Page);

/// <summary>The guide's first page: tiles that lead to the pages most people need, the ones setup needs first.</summary>
public sealed record GuideOverview(IReadOnlyList<GuideTileGroup> Groups) : GuideTopic(GuidePage.Overview);

public sealed record GuideTileGroup(string Heading, IReadOnlyList<GuideTile> Tiles);

public sealed record GuideTile(GuidePage Page, string Title, string Text);

/// <summary>How to get the keys, with a box for each: the Settings page's view model saves them.</summary>
public sealed record GuideKeys(SettingsViewModel Keys) : GuideTopic(GuidePage.Keys);

/// <summary>The picture of a shared library and what guards it, for the port sharing listens on.</summary>
public sealed record GuideSharingSafety(int Port) : GuideTopic(GuidePage.SharingSafety);

/// <summary>A page of text: an intro, then sections of steps or points, and a link to the app page it is about.</summary>
/// <param name="Intro">Null when the title says it all.</param>
public sealed record GuideArticle(
    GuidePage Page, string Group, string Title, string? Intro, IReadOnlyList<GuideSection> Sections, GuideLink? Link = null)
    : GuideTopic(Page);

/// <summary>A page's entry in the guide's sidebar.</summary>
public sealed partial class GuideEntry(GuidePage page, string title) : ObservableObject
{
    public GuidePage Page { get; } = page;

    public string Title { get; } = title;

    [ObservableProperty]
    public partial bool IsSelected { get; set; }
}

/// <summary>A heading in the guide's sidebar and its pages; the overview's group has no heading.</summary>
public sealed record GuideGroup(string? Name, IReadOnlyList<GuideEntry> Entries)
{
    public bool HasName => Name is not null;
}

/// <param name="Heading">Null for a section right under the intro.</param>
/// <param name="Numbered">Steps to follow in order; otherwise points.</param>
/// <param name="Table">A table under the heading, in place of lines or above them.</param>
public sealed record GuideSection(string? Heading, IReadOnlyList<string> Lines, bool Numbered = false, GuideTable? Table = null)
{
    public bool HasLines => Lines.Count > 0;

    public IReadOnlyList<GuideLine> Items { get; } =
        Lines.Select((text, i) => new GuideLine(Numbered ? $"{i + 1}." : "•", text)).ToList();
}

public sealed record GuideLine(string Marker, string Text);

/// <summary>A comparison: a header row, then one row per thing compared.</summary>
/// <param name="Columns">The header, the first column's included.</param>
/// <param name="Widths">Each column's share of the width; null for the first column half again as wide as the others.</param>
public sealed record GuideTable(IReadOnlyList<string> Columns, IReadOnlyList<GuideTableRow> Rows, IReadOnlyList<double>? Widths = null);

/// <summary>One row of a <see cref="GuideTable"/>: its name, with an icon when it is a player, and a cell per other column.</summary>
/// <param name="PlayerIds">The players the row is about: the icon is the first one found on this PC.</param>
/// <param name="FallbackIcon">The key of the drawn icon for when none of them is on this PC; null for no icon.</param>
/// <param name="IconPath">The program of the player found, filled in when the page is shown.</param>
public sealed record GuideTableRow(
    string Name, IReadOnlyList<string> Cells, IReadOnlyList<string>? PlayerIds = null, string? FallbackIcon = null, string? IconPath = null);

/// <param name="Target">A page key of <see cref="MainWindowViewModel"/>, or <see cref="GuideTopics.SearchTarget"/>.</param>
public sealed record GuideLink(string Label, string Target);

/// <summary>What the guide says, page by page, in sidebar order.</summary>
public static class GuideTopics
{
    /// <summary>The link target that opens the Ctrl+F search.</summary>
    public const string SearchTarget = "Search";

    /// <summary>The sidebar: the pages that are not articles, then the articles, each under its group.</summary>
    // Built on first use: the articles are set further down.
    public static IReadOnlyList<(GuidePage Page, string? Group, string Title)> Contents => s_contents ??= BuildContents();

    private static List<(GuidePage, string?, string)>? s_contents;

    private static List<(GuidePage, string?, string)> BuildContents()
    {
        var list = new List<(GuidePage, string?, string)> { (GuidePage.Overview, null, "Overview"), (GuidePage.Keys, "Getting started", "API keys") };
        foreach (var article in Articles)
        {
            list.Add((article.Page, article.Group, article.Title));
            if (article.Page == GuidePage.Share) list.Add((GuidePage.SharingSafety, "Sharing", "Sharing security"));
        }

        return list;
    }

    public static GuideOverview Overview { get; } = new(
    [
        new("Getting started",
        [
            new(GuidePage.Keys, "API keys", "Add a TMDB or OMDb API key."),
            new(GuidePage.Folders, "Add folders", "Choose the folders that hold your media."),
        ]),
        new("More features",
        [
            new(GuidePage.Players, "Players", "Choose the video player."),
            new(GuidePage.FixMatch, "Fix match", "Correct a wrongly identified title."),
            new(GuidePage.Search, "Search", "Search your library and TMDB."),
            new(GuidePage.Share, "Sharing", "Watch your library from another PC."),
        ]),
    ]);

    /// <summary>What each player does, as docs/players.md tells it.</summary>
    public static GuideTable PlayerTable { get; } = new(
        ["Player", "Position saved", "Opened yourself", "Joined library", "Watch together"],
        [
            new("MPC-HC, MPC-BE", ["Yes", "Yes (web interface on)", "Yes", "Yes"], ["mpc-hc", "mpc-be"], "PlayerIconMpc"),
            new("mpv, mpv.net", ["Yes", "Yes (after editing mpv.conf)", "Yes", "Yes"], ["mpv", PlayerDetector.MpvNetId], "PlayerIconMpv"),
            new("VLC", ["Yes", "Yes (web interface on, password set)", "Yes", "Yes"], ["vlc"], "PlayerIconVlc"),
            new("PotPlayer", ["Yes", "Yes", "Yes", "Yes"], [PlayerDetector.PotPlayerId], "PlayerIconPotPlayer"),
            new("Kodi", ["Yes", "Yes", "Yes", "Yes"], [PlayerDetector.KodiId], "PlayerIconKodi"),
            new("Media Player", ["Yes", "Yes", "No", "Sharing PC only"], [StoreApp.MediaPlayer.Id], "PlayerIconMediaPlayer"),
            new("Movies & TV", ["Yes", "Yes", "No", "Sharing PC only"], [StoreApp.MoviesAndTv.Id], "PlayerIconMoviesTv"),
            new("Other program", ["No", "No", "Yes", "No"]),
        ],
        // The setup in Opened yourself is the longest text, so that column gets the room.
        [14, 8, 16, 8, 10]);

    public static IReadOnlyList<GuideArticle> Articles { get; } =
    [
        new(GuidePage.Folders, "Getting started", "Add folders",
            null,
            [
                new(null,
                [
                    "In Folders, choose Add folder.",
                    "Pick a folder with films or shows. Subfolders are included.",
                    "Wait for the scan in the status bar to finish.",
                ], Numbered: true),
                new("A folder's buttons",
                [
                    "Locate…: points the folder to where it was moved or copied.",
                    "Disable: takes the folder's titles out of the library. Their progress and edits are kept. Enable brings them back.",
                    "Remove (bin icon): takes the folder's titles out of the library. Their progress and fixed matches are deleted.",
                ]),
                new("Notes",
                [
                    "Files are rescanned at every start and while the app is open.",
                    "Titles on an unplugged drive keep their progress and edits.",
                ]),
            ],
            new("Open Folders", MainWindowViewModel.FoldersPage)),

        new(GuidePage.Home, "Your library", "Home",
            null,
            [
                new(null,
                [
                    "Continue watching: titles you started, with the next episode of each show.",
                    "Recently added: titles most recently added to the library.",
                    "Reset episode progress, Reset show progress (right-click a show's Continue watching card): the episode or the whole show becomes unwatched.",
                    "Remove from recently added (right-click a Recently added card): takes the title off the list until a new file of it is added.",
                ]),
            ],
            new("Open Home", MainWindowViewModel.HomePage)),

        new(GuidePage.Browse, "Your library", "Movies and shows",
            "Press a poster to open the title's page.",
            [
                new("Find a title",
                [
                    "Search title: narrows the page by name.",
                    "Filters: genre, actor, director or creator, decade, rating, length, language, unwatched.",
                    "Sort menu: name, year or date added.",
                    "Show hidden: lists the titles you hid.",
                ]),
                new("Change titles",
                [
                    "Right-click a poster for its menu. On the keyboard, press the Menu key or Shift+F10.",
                    "Ctrl+click a poster, or hold the mouse button on it, to select several.",
                    "Shift+click selects a range. Ctrl+A selects every title shown. Escape ends the selection.",
                    "Rename and Hide leave the files as they are.",
                    "Delete from disk: lists the files, asks, then moves them to the Recycle Bin.",
                ]),
                new("A title's page",
                [
                    "Play: resumes where you stopped, or starts the next episode.",
                    "Episode graph: a show's seasons as a grid, coloured by rating or progress.",
                    "Refresh: fetches the title again from TMDB or OMDb.",
                    "Genres and cast (under the description): click a name to list its titles. Show all lists the whole cast.",
                    "Point at an actor's name to see their photo.",
                    "Change picture (right-click an actor's name): uses a picture from this PC for that person on every title. Only this PC shows it. Reset picture removes it.",
                    "Escape or Backspace: goes back. Escape also closes this Guide.",
                ]),
            ],
            new("Open Movies", MainWindowViewModel.MoviesPage)),

        new(GuidePage.Collections, "Your library", "Collections",
            "A collection groups related titles, such as a film series.",
            [
                new(null,
                [
                    "Right-click a title, or a selection, and choose Add to collection.",
                    "Pick a collection, or choose New collection and name it.",
                ], Numbered: true),
                new("From the Collections page",
                [
                    "Open a collection and choose Add titles.",
                    "Type a name, then click each title to add it. Click it again to take it out.",
                    "Choose Done.",
                ], Numbered: true),
                new("By dragging",
                [
                    "On Movies or Shows, drag a title onto a collection's name in the strip that appears. Selected titles go together.",
                    "In a collection, drag a title to a new place. On the Collections page, drag a collection the same way.",
                    "Sort by Name lists them by name. Sort by Custom shows your order again.",
                ]),
                new("Notes",
                [
                    "A title can be in several collections, and stays on Movies or Shows.",
                    "A title you add goes to the end of the collection.",
                    "Titles on your watchlist can be added too. A collection lists them under On the watchlist until their files are in your library.",
                    "Deleting a collection keeps its titles.",
                ]),
            ],
            new("Open Collections", MainWindowViewModel.CollectionsPage)),

        new(GuidePage.Watchlist, "Your library", "Watchlist",
            "Films and shows to get or watch later.",
            [
                new(null,
                [
                    "Press Ctrl+F and type the title.",
                    "Open it from the online results and choose Add to Watchlist.",
                ], Numbered: true),
                new("Notes",
                [
                    "The list works offline.",
                    "A title is marked Downloaded once its files are in your library.",
                    "A title leaves the list when you watch the film or start the show.",
                ]),
            ],
            new("Open Watchlist", MainWindowViewModel.WatchlistPage)),

        new(GuidePage.Search, "Your library", "Search",
            "Ctrl+F searches your library and TMDB.",
            [
                new(null,
                [
                    "Library titles show at once, offline too.",
                    "Results come in sections: Movies, Shows, People, Genres and Decades. The section that matches best comes first.",
                    "Show N more (under a section): lists the rest of the section.",
                    "Results tagged Library open the title's page in your library. Other results open its online page.",
                    "A genre, actor, director or decade such as \"90s\" lists its titles.",
                    "A person's page lists their titles in your library under Library, and their other TMDB titles under Online. Online needs a TMDB key. Voice marks a voice part; Director, a title they only directed.",
                    "Type > (the greater-than sign) at the start to list commands, such as Rescan library. Words after it narrow the list.",
                    "Search movies, Search shows, Search people (commands): keep the results to one section until you press Escape, or Backspace in an empty box.",
                    "An empty box lists your last 20 searches.",
                ]),
            ],
            new("Open search", SearchTarget)),

        new(GuidePage.EpisodeRatings, "Your library", "Fix episode ratings",
            null,
            [
                new("Download IMDb's ratings",
                [
                    "In Settings, click Download under IMDb pack.",
                    "Click Update for newer ratings.",
                ], Numbered: true),
                new("Find the episodes",
                [
                    "On the show's page, the episodes with no rating are listed above the graph.",
                    "Point at a blank cell in the graph to read why it has no rating.",
                ]),
                new("Find the score",
                [
                    "In Status, find the show's entry.",
                    "Click IMDb episode list or TMDB episode list. The season's page opens in your browser.",
                    "Note the episode's rating out of 10.",
                ], Numbered: true),
                new("Enter the score",
                [
                    "Right-click the episode in a graph or the episode list and choose Edit rating. If the menu lists IMDb and TMDB, pick the one you looked up.",
                    "Type a score from 1 to 10 and click Save.",
                ], Numbered: true),
                new("Notes",
                [
                    "A pencil marks a score you entered.",
                    "The episode is no longer listed under unavailable ratings on the show's page or counted in the show's Status entry.",
                    "Reset rating, in the episode's menu: brings back the provider's score.",
                    "Settings > Edited ratings lists every score you entered.",
                    "Check providers: asks IMDb and TMDB again.",
                    "Use provider rating: removes your edit.",
                ]),
            ]),

        new(GuidePage.Matching, "Matching", "Matching rules",
            "Each video file is matched by the first of these it has:",
            [
                new(null,
                [
                    "An id tag in the file or folder name: [tmdbid-123] or [imdbid-tt0123456].",
                    "An nfo file with a TMDB or IMDb id: the video's own .nfo, or movie.nfo or tvshow.nfo in its folder or up to two folders above.",
                    "The title and year in the name, searched online. A result that clearly beats the others is matched; otherwise the file waits in Needs review.",
                ], Numbered: true),
                new("Episodes",
                [
                    "S01E02 or 1x02 in the name gives the season and episode.",
                    "E02 at the start of the name takes its season from a folder such as Season 2, or season 1 without one.",
                    "S01E01-E02 marks a double episode.",
                ]),
                new("Notes",
                [
                    "With no TMDB or OMDb key, files wait until one is added.",
                    "Tags also work as tmdb-123 or imdbid=tt0123456, in (), [] or {}.",
                ]),
            ]),

        new(GuidePage.Review, "Matching", "Needs review",
            "Files that can't be identified for sure wait in Needs review, at the bottom of the sidebar.",
            [
                new(null,
                [
                    "Open Needs review.",
                    "Pick a candidate, or search TMDB for the title.",
                    "For a file that is neither a film nor a show, choose Not a movie or show.",
                ], Numbered: true),
                new("Notes",
                [
                    "Your pick applies to the other episodes in the same show folder.",
                ]),
            ],
            new("Open Needs review", MainWindowViewModel.ReviewPage)),

        new(GuidePage.FixMatch, "Matching", "Fix match",
            "Fix match moves a title's files to the right TMDB title.",
            [
                new(null,
                [
                    "On the title's page, choose Fix match from the ⋯ menu. Or right-click its poster.",
                    "Search for the right title and choose Use this.",
                ], Numbered: true),
                new("Match automatically",
                [
                    "Offered after a pick of your own. It drops your pick and identifies the files again.",
                    "A file that can't be identified for sure goes to Needs review.",
                ]),
                new("Notes",
                [
                    "A pick applies to the other episodes of that show folder, including ones added later.",
                    "Fix match needs the internet and a key.",
                ]),
            ]),

        new(GuidePage.NotMedia, "Matching", "Not a movie or show",
            "Takes a sample, a clip or another stray file out of the library.",
            [
                new(null,
                [
                    "On the title's page, open the ⋯ menu and choose Not a movie or show. In Needs review, use the button on the file's row.",
                    "Confirm.",
                ], Numbered: true),
                new("Notes",
                [
                    "The file stays on disk and isn't identified again.",
                    "Restore, on the Folders page: brings it back.",
                ]),
            ]),

        new(GuidePage.Players, "Watching", "Players",
            null,
            [
                new(null,
                [
                    "Open Settings.",
                    "Under Player, pick a player, or choose Other program… for any other.",
                ], Numbered: true),
                new("Player capabilities", [], Table: PlayerTable),
                new("Notes",
                [
                    "Opened yourself: needs Follow players you start yourself, under Settings > Other players, which also shows each player's setup.",
                    "Other program: ReelCabin asks whether you finished when it closes.",
                ]),
            ],
            new("Open Settings", MainWindowViewModel.SettingsPage)),

        new(GuidePage.Progress, "Watching", "Resume and watched",
            null,
            [
                new(null,
                [
                    "Play: resumes where you stopped, or starts the next episode.",
                    "A file counts as watched at 90% of its length.",
                    "Mark watched, Mark unwatched: set it by hand for an episode, a show or a selection.",
                    "Reset progress (right-click a card or an episode, or More actions on a title's page): forgets that it was watched and where you stopped.",
                    "Progress is kept offline, when a file moves and when its drive is unplugged.",
                ]),
            ],
            new("Open Home", MainWindowViewModel.HomePage)),

        new(GuidePage.Share, "Sharing", "Share your library",
            "Others watch your library from their own PCs. ReelCabin has to stay running on yours, in the tray at least.",
            [
                new(null,
                [
                    "In Sharing, turn sharing on. If Windows asks about the firewall, allow Private networks only.",
                    "Choose Add person and pick the folders they may see.",
                    "On your network: choose Add nearby device on their row and give them the 6-digit code. Anywhere else: choose New invite and send it.",
                ], Numbered: true),
                new("Notes",
                [
                    "An invite works once and lasts 24 hours. A code lasts 10 minutes.",
                    "For an invite used outside your home, enter your public address under Connection and forward the port on your router.",
                    "Each person has their own progress and uses your keys.",
                ]),
            ],
            new("Open Sharing", MainWindowViewModel.SharingPage)),

        new(GuidePage.Join, "Sharing", "Join a shared library",
            "Both PCs need ReelCabin.",
            [
                new("On the same network",
                [
                    "Ask the owner to choose Add nearby device on their Sharing page. A 6-digit code appears.",
                    "In Settings, under Join a shared library, choose Connect, then Find on this network.",
                    "Pick the library, type the code and choose a password.",
                ], Numbered: true),
                new("From anywhere else",
                [
                    "Ask the owner for an invite.",
                    "In Settings, under Join a shared library, choose Connect and paste the invite.",
                    "Choose a password.",
                ], Numbered: true),
                new("Notes",
                [
                    "You need no key of your own.",
                    "Use this PC's library, in Settings: returns to your own library.",
                ]),
            ],
            new("Open Settings", MainWindowViewModel.SettingsPage)),

        new(GuidePage.Settings, "Settings", "Settings and updates",
            null,
            [
                new(null,
                [
                    "TMDB key, OMDb key: paste a key and press Save. Show reveals a saved key.",
                    "IMDb pack: download or update IMDb ratings. Removing the pack keeps ratings saved in the library.",
                    "Show IMDb ratings first: sets the order on cards.",
                    "Episode graph ratings: choose a source. Auto follows the order on cards and fills gaps from the other source.",
                    "UI size, Poster size: scale text and posters.",
                    "Check for new versions: asks GitHub once a day. The status bar announces a newer version, and you install it yourself.",
                    "Library, settings and keys are kept in %LOCALAPPDATA%\\ReelCabin.",
                ]),
            ],
            new("Open Settings", MainWindowViewModel.SettingsPage)),
    ];
}
