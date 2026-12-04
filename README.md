<h1 align="center">ReelCabin</h1>

<p align="center">Browse your own films and series on Windows and pick up where you stopped, in the player you already use.</p>

<p align="center">
  <img src="docs/screenshots/home.png" alt="ReelCabin Home page: Continue watching with progress bars under each poster, and Recently added below" width="860">
</p>

ReelCabin finds the movies and series in your folders, fetches descriptions, posters and ratings from TMDB, OMDb or both
(OMDb brings IMDb's ratings), and remembers where you stopped. You play in MPC-HC, mpv, VLC, PotPlayer, Kodi or any other program, and it keeps your progress from that player,
even when you opened the player yourself.

> [!NOTE]
> 0.2 beta. Works on Windows 11, in English.

## Why ReelCabin

- Only [Sharing](#sharing) needs the app to keep running.
- Rename titles, hide them and fix matches in the app. The edits live in ReelCabin's database, so torrents keep seeding.
- It starts the player you already use and reads the position from it.
- Browsing, playback and progress work offline. Titles are identified when the connection returns.
- It keeps what it fetches and asks TMDB and OMDb for little: a finished show or a movie is fetched once, and
  [request limits](#ratings-and-fresh-data) keep it well inside what the free keys allow.

ReelCabin is for a Windows PC that plays local files, with an option to let family watch from their own PC or Android
phone. To stream to TVs, use a media server such as Plex or Jellyfin.

## Quick start

Download the installer ending in `win-x64-setup.exe` from the [latest release](https://github.com/feluminais/ReelCabin/releases)
and run it. Releases up to 0.2 name it `CozyCouch-…`. It needs no .NET and no administrator rights, and the release also
has a zip you can unpack anywhere. The installer is unsigned, so Windows SmartScreen warns once: choose **More info**,
then **Run anyway**.

To run from source instead, you need the .NET 10 SDK:

```bash
git clone https://github.com/feluminais/ReelCabin
cd ReelCabin
dotnet run --project src/ReelCabin.Desktop
```

Then:

1. The first start asks where your movies and shows are. Choose **Add folder** for files on this PC, or **Join a shared
   library** to watch someone else's (see [Sharing](#sharing)) and skip the next two steps.
2. On **Home**, choose **Add key** and paste your own TMDB key, OMDb key, or both (see
   [Your own API keys](#your-own-api-keys)). A key switches on identification and online search.
3. Choose **Add folder** and pick the folders that hold your media. Removing a folder removes its titles from the library.
4. Pick a player in **Settings**, or leave the detected one.

Building also keeps a ReelCabin shortcut on your desktop pointed at the latest build. A build in a linked git worktree leaves the shortcut alone. Set `ReelCabinNoShortcut=true` to skip it everywhere.

<p align="center">
  <img src="docs/screenshots/library.png" alt="The Movies page: a grid of posters with year, a filter box and a sort menu" width="860">
</p>

<p align="center"><sub>Screenshots use public-domain and Creative Commons films. Posters and descriptions come from TMDB.</sub></p>

## Your own API keys

ReelCabin ships with no keys. Both services below are free for personal use, and each person using the app gets their own
key, which is stored only in that PC's settings file and never leaves it except in requests to the service. Either key
on its own is enough.

While no key is saved, the app opens its guide at the **API keys** page, in a window of its own in the middle of the app.
That page walks through the steps below and has a box for each key. The guide's sidebar covers the rest of the app too:
folders, browsing, matching, players, sharing and settings. You can move and resize the window and keep using the app
beside it. **Skip for now** closes it until the next launch, and **Don't remind me again** keeps it from opening by
itself. **Guide**, at the bottom of the sidebar, opens it again, and **Key guide** in **Settings** opens it at the keys.

| Keys | Titles, posters and episodes from | Ratings shown |
| --- | --- | --- |
| TMDB only | TMDB, with episode stills and descriptions | TMDB's |
| OMDb only | OMDb: no episode stills, and a show's episode descriptions are fetched when you open it | IMDb's |
| Both | TMDB | Both on title pages and cards. **Show IMDb ratings first** sets their order. |

**TMDB key** (for identification, posters, descriptions and online search):

1. Make a free account at [themoviedb.org](https://www.themoviedb.org/signup) and sign in.
2. Open [Settings > API](https://www.themoviedb.org/settings/api) and request a key for personal use. Pick **Developer** and
   fill in the short form.
3. Copy the **API Key** (or the **API Read Access Token**, which works too) into ReelCabin under **Settings > TMDB key** and press **Save**.

**OMDb key** (for IMDb ratings, or for everything when there is no TMDB key):

1. Go to the [OMDb key page](https://www.omdbapi.com/apikey.aspx), choose **FREE** (1,000 requests a day) and enter your email.
2. OMDb emails you the key. If ReelCabin or OMDb says "Invalid API key" right away, open the activation link in that email first.
3. Paste the key into **Settings > OMDb key** and press **Save**.

The status bar says "No TMDB or OMDb key" or "OMDb key rejected" when a key is absent or wrong. Someone watching through your
[shared library](#sharing) uses your keys and needs none of their own.

## Players

ReelCabin detects MPC-HC, MPC-BE, mpv, mpv.net, VLC, PotPlayer, Kodi, Media Player and Movies & TV, lets you pick a
default or browse to any `.exe`, and resumes from where you stopped. It tracks position live in those players, and
launches any other program with the file and asks whether you finished when it closes. A file counts as watched at 90%
of its duration.

To record a player you started yourself, mpv and mpv.net need one line in `mpv.conf`, and MPC-HC, MPC-BE and VLC need
their web interface turned on. PotPlayer, Kodi, Media Player and Movies & TV need no setup.
Media Player and Movies & TV play only files on your PC, so they can't open a [shared library](#sharing).
Per-player details are in [docs/players.md](docs/players.md).

## Identification

ReelCabin reads the whole path, folder names included, and handles release noise, fansub names and episode ranges. A
`[tmdbid-123]` tag in a file or folder name is a certain match. Uncertain matches go to **Needs review** with
candidates and a search box, and your choice carries over to the other episodes in the same show folder. The full matching
rules are in [docs/identification.md](docs/identification.md).

<p align="center">
  <img src="docs/screenshots/review.png" alt="Needs review page: a file named Nosferatu (1922) with three candidate matches, and a Fix match search box below listing more" width="860">
</p>

## Browse and search

- Home shows what you started, the next episode of what you finished, and what was added recently.
- `Ctrl+F` opens one search box over your library (instant, works offline) and over TMDB, so you can read the description and
  rating of a show outside your library. Type `>` for commands such as *Rescan library*. With nothing typed it lists your
  last 20 searches.
- `Ctrl+F` also finds genres, actors, directors and decades ("90s") among your titles and your watchlist, and picking
  one lists what has it. A person found online lists their films and shows.
- **Movies**, **Shows** and the **Watchlist** filter by name, and under **Filters** by genre, actor, director or
  creator, decade, rating, length and language. Movies and shows can be narrowed to unwatched ones.
- A show's page has an episode graph: its seasons as a grid, coloured by TMDB rating or by how far you got.
- Right-click a poster (or press the Menu key or `Shift+F10`) to play, mark watched or unwatched, rename, change the
  poster, fix a wrong match, hide or delete a title without opening its page.
- A new poster can be another one from TMDB or a picture from your PC. The app keeps its own copy of the picture, and
  people watching your shared library see it too.
- A name, episode or rating line too long for its card scrolls slowly, resting at each end. **Settings > Display >
  Scroll long text** turns that off, as does switching off Windows' animation effects; then the line is cut short and
  pointing at a name shows all of it.
- To act on several titles at once, `Ctrl+click` one or hold the mouse button on it. Further clicks add and remove
  titles, `Shift+click` takes a range, `Ctrl+A` takes everything shown and `Escape` ends the selection.

<p align="center">
  <img src="docs/screenshots/show.png" alt="A show's page: poster, description, a Play button for the next episode, and the episode graph with watched and unwatched episodes beside their ratings" width="860">
</p>

## Watchlist

The **Watchlist** keeps films and shows you want to get or watch later. Find one with `Ctrl+F`, open its page and choose
**Add to Watchlist**. Its description, rating, poster, seasons, genres and cast are stored, so the list works offline.

A title whose files are in your library is marked **Downloaded**. It leaves the list once you watch the film, or start
the show, after adding it. People watching your shared library don't have a watchlist.

A saved film's data stays as it was fetched; **Refresh** on its page fetches it again.

## Collections

Collections group titles that belong together, such as a film series and its spin-off show. They have their own page,
**Collections**, where each one is a folder. Make one there with **New collection**, or with **Add to collection** on a
title or a selection. A title can be in several collections and stays on **Movies** or **Shows**.

Inside a collection, **Add titles** lists your library and your watchlist: type a name and click each title to add it,
or click it again to take it out. Watchlist titles you don't have yet are listed under **On the watchlist**, and move up
once their files are in your library.

Drag a title inside a collection to put it where you want it, and drag a collection on the **Collections** page the same
way. **Sort** switches between **Custom**, the order you made, and **Name**; sorting by name keeps the custom order for
when you switch back. Titles you never moved go newest first, and a title you add goes to the end. On **Movies** and
**Shows**, dragging a title, or a selection, shows your collections in a strip at the bottom: drop it on one to add it.

**Movies** and **Shows** have a **Custom** sort too. It starts in the order the titles were added, newest first, and
dragging a title there moves it. A title added later goes to the top.

Collections live in ReelCabin's database, so no file is moved or renamed, and deleting a collection keeps its titles.
People watching your shared library don't see collections.

## Ratings and fresh data

**IMDb and TMDB ratings.** Every rating carries a small TMDB or IMDb label, and cards show it under the title. A
**Continue watching** card shows the rating of the film or show, whichever episode it is on. With both keys, cards,
full lists, title pages and the episode hover card show both ratings, and **Show IMDb ratings first** decides which one
leads on cards and in search. Under **Episode graph ratings**, **Auto** follows that order and fills gaps from the other source.
Choose **IMDb** (via OMDb), **TMDB** or **IMDb pack** to colour the graph using one source.
Switching needs no new requests. Search results show an IMDb rating only for titles ReelCabin already has stored.

**Hiding ratings.** **Settings > Ratings** has a switch for the cards of **Continue watching**, **Recently added**,
**Movies** and **Shows**. With both keys it also has **TMDB ratings** and **IMDb ratings**, which cover every place a
rating appears: turn one off to see only the other, or both to see none. **TMDB icon** and **IMDb icon** take the
label off that source's ratings and leave the number. The rating filter and the watchlist's rating sort keep working
while ratings are hidden.

**Adding an OMDb key to a TMDB library.** Titles stored before the OMDb key have no IMDb rating yet. Saving the key asks
whether to fetch them, with the number of requests and how long that takes: one request per title and one per stored
season, in the background and within the limits below. It carries on after a restart until every title has one.

**Switching keys.** Titles and their stored data stay when keys change. Each title keeps the source it was found with: one
found through TMDB updates through TMDB, and one found through OMDb (stored under its IMDb id) through OMDb.

**What is kept and when it is checked.**

- Everything fetched about a title is stored: description, poster, ratings, genres, cast, seasons and episodes. A library
  from an earlier version gets genres and cast once in the background, one request per title.
- A movie or a finished show is fetched once. An ongoing show is checked at most once a day, and only when you open it.
- Titles you only looked at through search are kept for one day.
- Opening a show from search that is already in your library fetches it again first, so you can confirm it was not renewed.

**Refresh.** A title's page says when its data last came from the source ("Updated 3 h ago", exact time on hover) and has a
**Refresh** button. It fetches the whole show or film again: description, ratings, episodes, and whether a show is still
airing. It works once a minute per title. A viewer on a shared library sees the time but cannot refresh.

**Request limits.** ReelCabin counts its requests and keeps them under 900 a day and 150 an hour for OMDb (its free key
allows 1,000 a day) and 2,000 an hour for TMDB. The counts survive a restart. Over a limit it shows what it has stored and
says when requests are possible again.

## Library

- The library rescans on startup and skips files whose size and modified time are unchanged. A file watcher picks up new,
  changed and removed files while the app is open. While a folder keeps changing, as during a long copy, the app rescans
  it every five minutes. A file still being copied at the first of those rescans is also picked up as soon as the copy
  finishes. **Rescan library** on the status bar scans at once.
- If a drive is unplugged or a file moves, the title keeps its progress and edits and recovers when the file returns. A file
  with the same name and size that turns up elsewhere in a library folder is relinked automatically.
- **Delete from disk** is a separate, explicit action, for one title or a selection. It names the files, asks first and
  sends them to the Recycle Bin.
- The status bar shows what the app is doing, such as scanning, identifying, offline or key missing.

## Sharing

Family can watch your library from their own PC or [Android phone](#android). Sharing is off until you turn it on,
the app must stay running (in the tray is enough), and both sides run ReelCabin. On your own network they join with a
6-digit code, and no internet is needed; from elsewhere they paste a one-time invite. Each person sees the folders you
choose, and their progress is their own. The setup, ports and safety notes are in [docs/sharing.md](docs/sharing.md).

## Watch together

You and the people who watch your [shared library](#sharing) can watch one file together, each in their own player.
Press **Watch together** beside Play on a title's page, and the others press **Join** on their Home page. By default a
play, pause or seek in one player moves the others. Each person uses any [player ReelCabin detects](docs/players.md) and
keeps their own progress; Media Player and Movies & TV work only on the PC that shares. The details, and the upload speed it needs outside your home, are in
[docs/sharing.md](docs/sharing.md#watch-together).

## Android

The Android app watches a [shared library](#sharing) from a phone or tablet with Android 10 or newer. It has no library
of its own, so it needs a PC running ReelCabin with sharing on.

- Browse Home, Movies and Shows, search, and open a title's page.
- Play in the built-in player, which picks up where you stopped, switches audio and subtitle tracks and offers
  **Next episode**. Your progress goes to the PC, and a file counts as watched at 90%.
- **Open in another player** hands the file to VLC, mpv-android or another video player on the phone. VLC, mpv-android,
  MX Player, Just Player and Next Player tell the app where you stopped. With any other player the app asks "Did you
  finish?".
- Download a film, an episode or a whole season and watch it with no connection. Progress made offline reaches the PC
  the next time the phone connects.
- Join or start a [watch-together](#watch-together) session, in the built-in player.

The Android app has its own version numbers and its own releases. To install it, open the
[Releases page](https://github.com/feluminais/ReelCabin/releases) on the phone, pick the newest release tagged
`android-v…`, download `reelcabin-<version>.apk` (the `-armeabi-v7a` file for older 32-bit phones), open it and allow
the install when Android asks. Pairing works with the 6-digit code on your own network or with an invite from anywhere.
Both are in [docs/sharing.md](docs/sharing.md#android).

## Your data

Everything is under `%LOCALAPPDATA%\ReelCabin`, or `%LOCALAPPDATA%\CozyCouch` on a PC that ran CozyCouch before: the
SQLite library (with the stored title data, your collections and your search history and watchlist), cached posters, the
pictures you chose as posters and the settings file, which holds your TMDB and OMDb keys.

Once a day ReelCabin asks GitHub for the latest release, and the status bar says when a newer one exists. You download
and install it yourself. **Settings > About > Check for new versions** turns the check off.

## Development

```bash
dotnet build
dotnet test --solution ReelCabin.sln -- --parallel none
```

`--parallel none` is needed because the headless Avalonia tests aren't reliable under default parallelism.
`scripts/Coverage.ps1` runs the tests with coverage and writes an HTML report to `coverage-report/`. Warnings are errors, and
the Meziantou analyzers run on every build.

The real-player tests start each supported player and check that ReelCabin plays, drives and follows it. They need a
lab folder that holds a 60-second `video.mkv` and portable player builds in `<player id>\<version>\`; name it with
`-Lab` or `REELCABIN_PLAYER_LAB`. `scripts/Test-RealPlayers.ps1` runs them on a Windows desktop of their own, where
no player window shows or takes the focus. A full run takes about 13 minutes:

```powershell
scripts/Test-RealPlayers.ps1
```

| Switch | Runs |
| --- | --- |
| `-Only vlc`, `-Only vlc/3.0.24`, `-Only mpv.net,kodi` | Those players or builds. |
| `-Class RoomFlowTests` | Those test classes. |
| `-StoreApps` | Media Player, Movies & TV and Kodi from the Microsoft Store, which Windows opens on your own desktop. Their windows go to a second monitor when there is one. About 2 minutes. |
| `-Visible` | On your own desktop, to watch a player. |

The player ids are listed in `tests/ReelCabin.Core.Tests/RealPlayers/PlayerLab.cs`, and the version each player was
last tested with is in [docs/players.md](docs/players.md).

The solution has three projects under `src/`, each with a test project in `tests/`:

| Project | Covers |
| --- | --- |
| `ReelCabin.Desktop` | The Avalonia app. |
| `ReelCabin.Core` | The UI-free core: scanning, parsing, identification, TMDB, storage, player adapters. |
| `ReelCabin.Server` | The ASP.NET Core server behind [Sharing](#sharing), which the desktop app hosts. |

The app reaches the library through an interface, so a shared library on another PC can stand in for the local one.

The Android app is in `android/` and builds with JDK 17 or newer (CI uses Temurin 21) and Android SDK 36:

```bash
cd android
./gradlew qualityCheck :app:assembleDebug
```

`qualityCheck` runs detekt, Android lint and the unit tests, which also decode the JSON samples the C# tests write to
`tests/fixtures/`. `scripts/release-android.ps1` builds the signed release APKs, commits the new version and tags it
`android-v<version>`, locally. It reads `RELEASE_KEYSTORE_PATH`, `RELEASE_STORE_PASSWORD`, `RELEASE_KEY_ALIAS` and
`RELEASE_KEY_PASSWORD` from `android/local.properties` or the environment, and stops without them.
`./gradlew :app:assembleR8check` builds the same shrunk APKs signed with the debug key, as "ReelCabin R8" under its own
application id, to check R8's output without the release key.

After a fresh clone, run `dotnet tool restore && dotnet husky install` once. The pre-commit hook scans staged changes for
secrets with [gitleaks](https://github.com/gitleaks/gitleaks) when it's installed. To point the app at a throwaway data folder,
for tests or screenshots, set the `REELCABIN_DATA_DIR` environment variable before starting it.

Bug reports and feature requests go to [Issues](https://github.com/feluminais/ReelCabin/issues).

## Licence

Copyright (C) 2026 feluminais. ReelCabin is free software under the [GNU General Public License v3.0](LICENSE). You may
use, change and share it, but a modified version you distribute must come with its source under the same licence.

## Credits

This product uses the TMDB API but is not endorsed or certified by TMDB. Metadata and images come from
[The Movie Database](https://www.themoviedb.org). IMDb ratings, and titles when there is no TMDB key, come from IMDb through
[OMDb](https://www.omdbapi.com).

The Gruvbox Dark theme uses the colours of [Gruvbox](https://github.com/morhetz/gruvbox) by Pavel Pertsev, under the MIT
licence. The Gruvbox name belongs to that project.
