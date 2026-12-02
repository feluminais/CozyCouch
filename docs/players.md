# Players

ReelCabin detects MPC-HC, MPC-BE, mpv and VLC, lets you pick a default or browse to any `.exe`, and resumes from where you
stopped.

| Player | Started from ReelCabin | Opened by you |
| --- | --- | --- |
| MPC-HC | Live, in slave mode through its remote-control messages. Default settings work. | Live, with its web interface on |
| MPC-BE | Live, the same way as MPC-HC, which it is a fork of | Live, with its web interface on |
| mpv | Live, through JSON IPC over a named pipe | Live, with `input-ipc-server` set |
| VLC | Live, through its web interface on localhost | Live, with its web interface and Lua password set |
| Any other program | Opens the file, then asks whether you finished when it closes | Not followed |

Live means position is saved while you watch. [Following a player you opened yourself](#following-a-player-you-opened-yourself)
has the setup.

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
