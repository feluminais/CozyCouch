using CommunityToolkit.Mvvm.ComponentModel;

namespace CozyCouch.Desktop.ViewModels;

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

/// <summary>The guide's first page: what CozyCouch does and tiles that lead to the pages most people need.</summary>
public sealed record GuideOverview(string Intro, IReadOnlyList<GuideTile> Tiles) : GuideTopic(GuidePage.Overview);

public sealed record GuideTile(GuidePage Page, string Title, string Text);

/// <summary>How to get the keys, with a box for each: the Settings page's view model saves them.</summary>
public sealed record GuideKeys(SettingsViewModel Keys) : GuideTopic(GuidePage.Keys);

/// <summary>The picture of a shared library and what guards it, for the port sharing listens on.</summary>
public sealed record GuideSharingSafety(int Port) : GuideTopic(GuidePage.SharingSafety);

/// <summary>A page of text: an intro, then sections of steps or points, and a link to the app page it is about.</summary>
public sealed record GuideArticle(
    GuidePage Page, string Group, string Title, string Intro, IReadOnlyList<GuideSection> Sections, GuideLink? Link = null)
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
public sealed record GuideSection(string? Heading, IReadOnlyList<string> Lines, bool Numbered = false)
{
    public IReadOnlyList<GuideLine> Items { get; } =
        Lines.Select((text, i) => new GuideLine(Numbered ? $"{i + 1}." : "•", text)).ToList();
}

public sealed record GuideLine(string Marker, string Text);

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
            if (article.Page == GuidePage.Share) list.Add((GuidePage.SharingSafety, "Sharing", "How sharing works"));
        }

        return list;
    }

    public static GuideOverview Overview { get; } = new(
        "CozyCouch finds the films and shows in your folders, fetches their details and remembers where you stopped. Add a key and a folder to begin.",
        [
            new(GuidePage.Keys, "API keys", "Get a free key, so CozyCouch can identify your titles."),
            new(GuidePage.Folders, "Add folders", "Point CozyCouch at the folders that hold your media."),
            new(GuidePage.Players, "Players", "Choose the player CozyCouch starts."),
            new(GuidePage.FixMatch, "Fix match", "Move a file that landed on the wrong title."),
            new(GuidePage.Search, "Search", "Find titles in your library and on TMDB with Ctrl+F."),
            new(GuidePage.Share, "Sharing", "Let family watch your library from their own PCs."),
        ]);

    public static IReadOnlyList<GuideArticle> Articles { get; } =
    [
        new(GuidePage.Folders, "Getting started", "Add folders",
            "CozyCouch reads the folders you add and finds the films and shows in them.",
            [
                new(null,
                [
                    "Open Folders and choose Add folder.",
                    "Pick a folder that holds films, shows or both. Its subfolders are read too.",
                    "Wait while the status bar shows the scan and identification.",
                ], Numbered: true),
                new("Good to know",
                [
                    "Every start rescans, and new, changed and removed files are picked up while the app is open.",
                    "Titles on an unplugged drive keep their progress and edits and come back with it.",
                    "Remove takes a folder's titles out of the library. Disable keeps their progress and edits, and Locate… finds a folder that moved.",
                    "A [tmdbid-123] tag in a file or folder name matches that TMDB title for certain.",
                ]),
            ],
            new("Open Folders", MainWindowViewModel.FoldersPage)),

        new(GuidePage.Home, "Your library", "Home",
            "Home shows what to watch next.",
            [
                new(null,
                [
                    "Continue watching lists what you started and the next episode of a show you're watching.",
                    "Recently added lists the newest titles in your folders.",
                    "The arrow beside a row lists all of it.",
                    "Remove from list, in a card's menu, takes a title off Continue watching and keeps its progress.",
                ]),
            ],
            new("Open Home", MainWindowViewModel.HomePage)),

        new(GuidePage.Browse, "Your library", "Movies and shows",
            "Movies and Shows list every title in your library as posters. Press one to open its page.",
            [
                new("Find a title",
                [
                    "Type in the filter box to narrow the page by name.",
                    "Filters narrows it by genre, actor, director or creator, decade, rating, length and language, or to unwatched titles.",
                    "The sort menu orders by name, year or date added.",
                    "Show hidden lists the titles you hid.",
                ]),
                new("Change titles",
                [
                    "Right-click a poster, or press the Menu key or Shift+F10, to play, mark watched, rename, change the poster, fix the match, hide or delete it.",
                    "Ctrl+click a poster, or hold the mouse button on it, to select several. Shift+click takes a range, Ctrl+A takes every title shown and Escape ends the selection.",
                    "Rename and Hide change only CozyCouch's database, so files keep their names and torrents keep seeding.",
                    "Delete from disk names the files, asks first and sends them to the Recycle Bin.",
                ]),
                new("A title's page",
                [
                    "Play starts the next episode, or resumes where you stopped.",
                    "A show's episode graph shows its seasons as a grid, coloured by rating or by how far you got.",
                    "Refresh fetches the title again from TMDB or OMDb.",
                ]),
            ],
            new("Open Movies", MainWindowViewModel.MoviesPage)),

        new(GuidePage.Collections, "Your library", "Collections",
            "A collection groups titles that belong together, such as a film series and its spin-off show.",
            [
                new(null,
                [
                    "Right-click a title, or a selection, and choose Add to collection.",
                    "Pick a collection, or choose New collection and name it.",
                ], Numbered: true),
                new("Good to know",
                [
                    "A collection shows as a folder at the top of Movies and Shows, wherever it holds a title of that kind.",
                    "A title is in one collection at most.",
                    "Deleting a collection puts its titles back on the page. No file is moved or renamed.",
                ]),
            ],
            new("Open Movies", MainWindowViewModel.MoviesPage)),

        new(GuidePage.Watchlist, "Your library", "Watchlist",
            "The Watchlist keeps films and shows you want to get or watch later.",
            [
                new(null,
                [
                    "Press Ctrl+F and type the title.",
                    "Open it from the online results and choose Add to Watchlist.",
                ], Numbered: true),
                new("Good to know",
                [
                    "Its description, rating, poster, seasons and cast are stored, so the list works offline.",
                    "Once its files are in your library, it's marked Downloaded.",
                    "It leaves the list when you watch the film or start the show.",
                ]),
            ],
            new("Open Watchlist", MainWindowViewModel.WatchlistPage)),

        new(GuidePage.Search, "Your library", "Search",
            "Ctrl+F opens one search box over your library and TMDB.",
            [
                new(null,
                [
                    "Titles in your library show at once, offline too.",
                    "Online results open a title's page with its description and rating, even when it isn't in your library.",
                    "Genres, actors, directors and decades such as \"90s\" list the titles that have them.",
                    "Type > for commands, such as Rescan library.",
                    "With nothing typed, the box lists your last 20 searches.",
                ]),
            ],
            new("Open search", SearchTarget)),

        new(GuidePage.EpisodeRatings, "Your library", "Fix episode ratings",
            "The rating service sometimes sends no score for an episode. IMDb's ratings file has most of them, and you can enter a score yourself.",
            [
                new("Download IMDb's ratings",
                [
                    "Open Settings and find IMDb ratings file.",
                    "Click Download. The file holds IMDb's ratings for every episode, and the missing scores fill in when it has loaded.",
                    "Click Update there later to get newer ratings.",
                ], Numbered: true),
                new("Find the episodes",
                [
                    "Open the show's page. A line above the graph, such as 2 IMDb ratings unavailable, lists the episodes. With more than three, click the count to open the list.",
                    "Click an episode in the list to go to it.",
                    "Point at a blank cell in the graph to read why it has no rating.",
                ]),
                new("Find the score",
                [
                    "Open Activity. A show with missing ratings has one entry there.",
                    "Click IMDb episode list or TMDB episode list on that entry. The provider's page for the season opens in your browser.",
                    "Find the episode by its number and note its rating out of 10.",
                ], Numbered: true),
                new("Enter the score",
                [
                    "Right-click the episode in the Progress graph, the Ratings graph or the episode list, and choose Edit rating. If the menu lists IMDb and TMDB, pick the one you looked up.",
                    "Type the score, from 1 to 10, and click Save.",
                ], Numbered: true),
                new("Good to know",
                [
                    "A pencil marks a score you entered wherever it is shown.",
                    "The episode leaves the list on the show's page. The show's entry in Activity counts one fewer, and goes when none is left.",
                    "To see the provider's score again, right-click the episode and choose Reset rating.",
                    "Settings, on the Edited ratings tab, lists every score you entered beside the provider's. Check providers asks IMDb and TMDB again. Use provider rating removes your edit.",
                ]),
            ]),

        new(GuidePage.Review, "Matching", "Needs review",
            "A file CozyCouch can't place for sure waits in Needs review. Its entry shows at the bottom of the sidebar, with a count, while a file waits.",
            [
                new(null,
                [
                    "Open Needs review.",
                    "Pick one of the candidates, or search TMDB for the right title.",
                    "For a file that is neither a film nor a show, choose Not a movie or show.",
                ], Numbered: true),
                new("Good to know",
                [
                    "Your pick carries over to the other episodes in the same show folder.",
                ]),
            ],
            new("Open Needs review", MainWindowViewModel.ReviewPage)),

        new(GuidePage.FixMatch, "Matching", "Fix match",
            "Fix match moves a title's files to the right TMDB title when CozyCouch picked the wrong one.",
            [
                new(null,
                [
                    "Open the title's page and choose Fix match from the ⋯ menu, or right-click its poster.",
                    "Search for the right title and choose Use this.",
                ], Numbered: true),
                new("Match automatically",
                [
                    "After a pick of your own, Fix match also offers Match automatically. It forgets your pick and searches again, as when the files were first found.",
                    "The page then shows the title found. A file CozyCouch isn't sure of goes to Needs review.",
                ]),
                new("Good to know",
                [
                    "A pick carries over to the other episodes of that show folder, including ones added later.",
                    "Fixing a match needs the internet and a key.",
                ]),
            ]),

        new(GuidePage.NotMedia, "Matching", "Not a movie or show",
            "A sample, a clip or anything else that isn't a film or a show can leave the library.",
            [
                new(null,
                [
                    "On the title's page, open the ⋯ menu and choose Not a movie or show. In Needs review, the button is on the file's row.",
                    "Confirm.",
                ], Numbered: true),
                new("Good to know",
                [
                    "The file stays on disk and isn't identified again.",
                ]),
            ]),

        new(GuidePage.Players, "Watching", "Players",
            "CozyCouch starts the player you already use and reads the position from it.",
            [
                new(null,
                [
                    "Open Settings.",
                    "Under Player, pick a detected player, or browse to any program.",
                ], Numbered: true),
                new("How each player is followed",
                [
                    "MPC-HC, MPC-BE, mpv and VLC report the position while you watch.",
                    "Any other program gets the file, and CozyCouch asks whether you finished when it closes.",
                    "A player you start yourself is followed too. mpv needs one line in mpv.conf, and the others need their web interface on, at the port Settings shows.",
                ]),
            ],
            new("Open Settings", MainWindowViewModel.SettingsPage)),

        new(GuidePage.Progress, "Watching", "Resume and watched",
            "CozyCouch remembers where you stopped in each file.",
            [
                new(null,
                [
                    "Play on a title's page resumes where you stopped, or starts the next episode.",
                    "A file counts as watched at 90% of its length.",
                    "Mark watched and Mark unwatched set it by hand, for an episode, a whole show or a selection.",
                    "Progress is kept offline, and stays when a file moves or a drive is unplugged.",
                ]),
            ],
            new("Open Home", MainWindowViewModel.HomePage)),

        new(GuidePage.Share, "Sharing", "Share your library",
            "Family and friends can watch your library from their own PCs with CozyCouch. Your PC has to keep CozyCouch running, in the tray at least.",
            [
                new(null,
                [
                    "Open Sharing and turn sharing on. When Windows asks about the firewall, allow Private networks only.",
                    "Choose Add person and pick the folders they may see.",
                    "On your own network, choose Add nearby device on their row and give them the 6-digit code. From anywhere else, choose New invite and send it.",
                ], Numbered: true),
                new("Good to know",
                [
                    "An invite works once and lasts 24 hours. A code lasts 10 minutes.",
                    "For an invite used outside your home, enter your public address under Connection and forward the port on your router.",
                    "Each person's progress is their own, and they use your keys.",
                ]),
            ],
            new("Open Sharing", MainWindowViewModel.SharingPage)),

        new(GuidePage.Join, "Sharing", "Join a shared library",
            "With CozyCouch on both PCs, you can watch a library someone shares with you.",
            [
                new("On the same network",
                [
                    "Ask them to choose Add nearby device on their Sharing page. A 6-digit code appears.",
                    "In Settings, under Someone else's library, choose Connect to a server, then Find on this network.",
                    "Pick their library, type the code and choose a password.",
                ], Numbered: true),
                new("From anywhere else",
                [
                    "Ask them for an invite.",
                    "Choose Connect to a server and paste the invite.",
                    "Choose a password.",
                ], Numbered: true),
                new("Good to know",
                [
                    "You need no key of your own.",
                    "Use this PC's library, in Settings, takes you back to your own library.",
                ]),
            ],
            new("Open Settings", MainWindowViewModel.SettingsPage)),

        new(GuidePage.Settings, "Settings", "Settings and updates",
            "Settings holds your keys, the player and the sizes the app is drawn at.",
            [
                new(null,
                [
                    "TMDB key and OMDb key: paste a key and press Save. Show reveals a saved key.",
                    "IMDb ratings file: Download fetches IMDb's ratings to this PC, so they need no OMDb key. Update fetches them again and Remove deletes them.",
                    "Show IMDb ratings first picks the rating cards show, when you have both TMDB and IMDb ratings.",
                    "UI size and Poster size make text and posters larger or smaller.",
                    "Check for new versions asks GitHub once a day. The status bar says when a newer version is out, and you install it yourself.",
                    "Your library, settings and keys are kept in %LOCALAPPDATA%\\CozyCouch.",
                ]),
            ],
            new("Open Settings", MainWindowViewModel.SettingsPage)),
    ];
}
