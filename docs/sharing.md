# Sharing

You can let family watch your library from their own PC. Sharing is off until you turn it on in the **Sharing** page, and
the app must stay running, in the tray at least, for people to connect. It works through CozyCouch on both sides.

## Set it up

1. Turn sharing on. It listens on port `47880` over HTTPS, and on UDP `47880` for devices looking for it, on every
   network this PC is connected to. The first time, Windows asks about the firewall: allow Private networks only.
2. Choose **Add person** and pick the folders they may see.
3. They install CozyCouch from the [latest release](https://github.com/feluminais/CozyCouch/releases). Windows
   SmartScreen warns once, because the installer is unsigned.

Then connect their PC in one of two ways.

## On your own network

This needs a router and no internet. Without internet, copy the installer over on a USB drive.

1. On the Sharing page, choose **Add nearby device** on their row, or in the dialog that shows their invite. A 6-digit
   code appears. It lasts 10 minutes, works once and stops working after 3 wrong tries.
2. On their PC, choose **Connect to a server**, then **Find on this network**.
3. They pick your library, type the code and choose a password.

If the list stays empty, check that both PCs are on the same network (a guest Wi-Fi keeps them apart), that Windows
calls that network Private on your PC and that the code is still showing. **Enter address** connects by this PC's address,
which the Sharing page shows under **Connection**.

## From anywhere else

1. Under **Connection**, enter your public address (a name or IP that reaches this PC) and save. Forward TCP port `47880`
   to this PC on your router.
2. Create an invite and send it. It lasts 24 hours and works once.
3. They choose **Connect to a server**, paste the invite and choose a password.

Invites carry this PC's addresses on your network and the public one, plus a home address if you typed one.

## What they get

They browse, search and play from your library, and their progress is their own. A device unused for 90 days is signed
out, and signing back in takes the password. If your router gives this PC a new address, their PC finds it again on the
same network.

Without internet they can still browse, play and keep their progress. This PC fetches posters and episode pictures ahead
of time, for the seasons it already knows. Searching outside your library needs internet.
Files that a symbolic link or junction brings into a folder are skipped, and the Sharing page counts them. Replacing your
certificate means everyone needs a new invite. If this PC connects to someone else's server for a while, sharing comes back
on when you switch back to your own library.
