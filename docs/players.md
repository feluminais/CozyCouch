# Players

ReelCabin detects MPC-HC, MPC-BE, mpv and VLC, lets you pick a default or browse to any `.exe`, and resumes from where you
stopped.

| Player | Play from ReelCabin | Resume | Progress saved while you watch | Followed when you open it yourself | Watch together | Tested with |
| --- | --- | --- | --- | --- | --- | --- |
| MPC-HC | Yes | Yes | Yes | With its web interface on | Yes | 2.8.5, 2026-12-03 |
| MPC-BE | Yes | Yes | Yes | With its web interface on | Yes | 1.9.3, 2026-12-03 |
| mpv | Yes | Yes | Yes | With `input-ipc-server` set | Yes | 0.42.0, 2026-12-03 |
| VLC | Yes | Yes | Yes | With its web interface and password set | Yes | 3.0.24, 2026-12-03 |
| Any other program | Yes | No | No | No | No | |

**Tested with** is the newest version the tests have run against the real player, and the day they passed.
[Following a player you opened yourself](#following-a-player-you-opened-yourself) has the setup for
**Followed when you open it yourself**.

How ReelCabin talks to each player it starts:

| Player | Through |
| --- | --- |
| MPC-HC | Its remote-control messages (slave mode). Default settings work. |
| MPC-BE | The same messages as MPC-HC, which it is a fork of |
| mpv | JSON IPC over a named pipe |
| VLC | Its web interface on localhost |

Players are found in the standard install folders, the registry's uninstall entries and `PATH`. You install the player
yourself. When none is found, **Settings** and the activity panel say so.

Position is saved every few seconds, on pause, at the end of the stream and when the player closes. A file counts as
watched at 90% of its duration. A file stopped before that point stays in progress.

A player that opens the file and never reports back has no position to save. When it closes, the activity panel says
that it reported no progress, and ReelCabin asks whether you finished.

## Following a player you opened yourself

Start mpv, VLC or MPC-HC the way you always do, and ReelCabin notices, attaches and records progress for any library file
you play. With **Follow players I open myself** on (the default), it looks every few seconds for a player started outside ReelCabin.
The player has to be set up to listen:

- **mpv:** add this line to `mpv.conf` and restart mpv.

  ```
  input-ipc-server=\\.\pipe\reelcabin-mpv
  ```

  An `mpv.conf` with the older `cozycouch-mpv` pipe name still works.

- **MPC-HC and MPC-BE:** turn on the web interface under *Options › Player* and enter its port in Settings (default 13579).
- **VLC:** turn on *Web* under *Interface › Main interfaces* (show all settings), set its Lua password, and enter the port
  (default 8080) and password in Settings.

Only files in your library are recorded.
