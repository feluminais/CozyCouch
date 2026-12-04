<h1 align="center">ReelCabin</h1>

<p align="center">Oversee and share your media.</p>

<p align="center">
  <img src="docs/screenshots/overview.webp" alt="Five ReelCabin pages: Home with Continue watching and Recently added, a show's page with its episode grid, the Movies poster grid, the Collections page with five collections, and Ctrl+F search over the Watchlist" width="860">
</p>

ReelCabin is a Windows app for the films and series in your own folders. It finds and identifies them, fetches
posters, descriptions and ratings, and remembers where you stopped in whichever player you use. Family can watch the
same library from their own PC or Android phone.

> [!NOTE]
> 0.2 beta. Works on Windows 11, in English.

## Why ReelCabin

- It plays in the player you already use (MPC-HC, mpv, VLC, PotPlayer, Kodi or any other) and keeps your progress,
  even when you opened the player yourself.
- Renames, hidden titles and fixed matches live in ReelCabin's database, so files stay as they are and torrents keep
  seeding.
- Browsing, playback and progress work offline. Titles are identified when the connection returns.
- Only [sharing](#share) needs the app to keep running.
- It asks TMDB and OMDb for little: a finished show or a movie is fetched once, and
  [request limits](docs/features.md#ratings-and-fresh-data) keep it well inside what the free keys allow.

ReelCabin is for a Windows PC that plays local files. To stream to TVs, use a media server such as Plex or Jellyfin.

## Quick start

Download the installer ending in `win-x64-setup.exe` from the [latest release](https://github.com/feluminais/ReelCabin/releases)
and run it. Releases up to 0.2 name it `CozyCouch-…`. It needs no .NET and no administrator rights, and the release also
has a zip you can unpack anywhere. The installer is unsigned, so Windows SmartScreen warns once: choose **More info**,
then **Run anyway**.

1. The first start asks where your movies and shows are. Choose **Add folder** for files on this PC, or **Join a shared
   library** to watch someone else's (see [Share](#share)) and skip the next two steps.
2. On **Home**, choose **Add key** and paste your own free TMDB key, OMDb key, or both. The app's guide walks through
   getting one, and so does [docs/api-keys.md](docs/api-keys.md).
3. Choose **Add folder** and pick the folders that hold your media.
4. Pick a player in **Settings**, or leave the detected one.

To run from source, see [docs/development.md](docs/development.md).

## Identify

<p align="center">
  <img src="docs/screenshots/identify.webp" alt="Needs review page: a file named Metropolis.mkv with three films called Metropolis to choose from, and Plan 9 from Outer Space with three candidates" width="860">
</p>

ReelCabin reads the whole path, folder names included, and handles release noise, fansub names and episode ranges. A
`[tmdbid-123]` tag in a file or folder name is a certain match. Uncertain matches go to **Needs review** with
candidates and a search box, and your choice carries over to the other episodes in the same show folder.

Titles, posters and descriptions come from TMDB, OMDb or both; OMDb brings IMDb's ratings. Each person brings their own
free key, and either one is enough ([how to get them](docs/api-keys.md)). The matching rules are in
[docs/identification.md](docs/identification.md).

## Play, track and rate

<p align="center">
  <img src="docs/screenshots/episodes.webp" alt="The episode grids of a six-season show: on the left, watched episodes up to season 4 episode 7, which is started; on the right, each episode's rating coloured from great to bad" width="860">
</p>

- ReelCabin detects MPC-HC, MPC-BE, mpv, mpv.net, VLC, PotPlayer, Kodi, Media Player and Movies & TV, or launches any
  `.exe` you pick, and resumes where you stopped. A file counts as watched at 90%.
- It tracks position live in the detected players, also when you started the player yourself. Setup per player is in
  [docs/players.md](docs/players.md).
- Home shows what you started, the next episode of what you finished, and what was added recently.
- A show's page grids its seasons twice: how far you got, and each episode's rating from TMDB, IMDb (via OMDb) or the
  IMDb ratings pack.
- `Ctrl+F` searches your library offline and TMDB online, including actors, directors, genres and decades.

The watchlist, collections, filters, ratings and how the library stays current are in
[docs/features.md](docs/features.md).

## Share

<p align="center">
  <img src="docs/screenshots/sharing.webp" alt="Sharing page: sharing on, two people besides the owner, and recent activity such as Sam started The Lucy Show S04E07" width="860">
</p>

Family can watch your library from their own PC or [Android phone](#android). Sharing is off until you turn it on,
the app must stay running (in the tray is enough), and both sides run ReelCabin. On your own network they join with a
6-digit code, and no internet is needed; from elsewhere they paste a one-time invite. Each person sees the folders you
choose, and their progress is their own. The setup, ports and safety notes are in [docs/sharing.md](docs/sharing.md).

### Watch together

You and the people who watch your shared library can watch one file together, each in their own player.
Press **Watch together** beside Play on a title's page, and the others press **Join** on their Home page. By default a
play, pause or seek in one player moves the others. Media Player and Movies & TV work only on the PC that shares. The
details, and the upload speed it needs outside your home, are in [docs/sharing.md](docs/sharing.md#watch-together).

### Android

The Android app watches a shared library from a phone or tablet with Android 10 or newer. It has no library of its
own, so it needs a PC running ReelCabin with sharing on.

- Browse Home, Movies and Shows, search, and open a title's page.
- Play in the built-in player, which picks up where you stopped, switches audio and subtitle tracks and offers
  **Next episode**. Your progress goes to the PC, and a file counts as watched at 90%.
- **Open in another player** hands the file to VLC, mpv-android or another video player on the phone. VLC, mpv-android,
  MX Player, Just Player and Next Player tell the app where you stopped. With any other player the app asks "Did you
  finish?".
- Download a film, an episode or a whole season and watch it with no connection. Progress made offline reaches the PC
  the next time the phone connects.
- Join or start a watch-together session, in the built-in player.

The Android app has its own version numbers and its own releases. To install it, open the
[Releases page](https://github.com/feluminais/ReelCabin/releases) on the phone, pick the newest release tagged
`android-v…`, download `reelcabin-<version>.apk` (the `-armeabi-v7a` file for older 32-bit phones), open it and allow
the install when Android asks. Pairing works with the 6-digit code on your own network or with an invite from anywhere.
Both are in [docs/sharing.md](docs/sharing.md#android).

## Customize

<p align="center">
  <img src="docs/screenshots/settings.webp" alt="Display settings: UI size, Poster size, and the Theme list open with Star Platinum, Purple Haze and Hierophant Green" width="860">
</p>

- Themes: **Default** follows Windows' light or dark mode, and **Light** and **Dark** stay put. **Star Platinum** is
  deep indigo with gold, **Purple Haze** is black with purple accents, and **Hierophant Green** has warm grey surfaces
  and a green accent.
- **UI size** from 90% to 150%, **Poster size** small, medium or large, and **Grow text and posters with window size**.
- **Settings > Ratings** picks which ratings show and where, which source leads, and whether the TMDB and IMDb labels
  appear.
- Rename any title, season or episode, change its poster to another from TMDB or a picture from your PC, hide it, or
  fix its match.
- Group titles into collections, and drag titles and collections into your own order.
- **Low-spec mode** for older PCs: **No animations or shadows** and **Use less memory for posters**.

## Your data

Everything is under `%LOCALAPPDATA%\ReelCabin`, or `%LOCALAPPDATA%\CozyCouch` on a PC that ran CozyCouch before: the
SQLite library (with the stored title data, your collections and your search history and watchlist), cached posters, the
pictures you chose as posters and the settings file, which holds your TMDB and OMDb keys.

Once a day ReelCabin asks GitHub for the latest release, and the status bar says when a newer one exists. You download
and install it yourself. **Settings > About > Check for new versions** turns the check off.

## Documentation

- [docs/features.md](docs/features.md): browsing and search, watchlist, collections, ratings, the library
- [docs/api-keys.md](docs/api-keys.md): getting a TMDB or OMDb key
- [docs/players.md](docs/players.md): setup and tested version per player
- [docs/identification.md](docs/identification.md): matching rules
- [docs/sharing.md](docs/sharing.md): sharing, watch together, Android pairing
- [docs/development.md](docs/development.md): building, tests, the Android app

Bug reports and feature requests go to [Issues](https://github.com/feluminais/ReelCabin/issues).

## Licence

Copyright (C) 2026 feluminais. ReelCabin is free software under the [GNU General Public License v3.0](LICENSE). You may
use, change and share it, but a modified version you distribute must come with its source under the same licence.

## Credits

This product uses the TMDB API but is not endorsed or certified by TMDB. Metadata and images come from
[The Movie Database](https://www.themoviedb.org). IMDb ratings, and titles when there is no TMDB key, come from IMDb through
[OMDb](https://www.omdbapi.com). Screenshots show public-domain and Creative Commons films, and series with public-domain episodes.

The Hierophant Green theme uses the colours of [Gruvbox](https://github.com/morhetz/gruvbox) by Pavel Pertsev, under the MIT
licence. The Gruvbox name belongs to that project.
