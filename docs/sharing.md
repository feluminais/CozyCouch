# Sharing

You can let family watch your library from their own PC. Sharing is off until you turn it on in the **Sharing** page, and
the app must stay running, in the tray at least, for people to connect. It works through ReelCabin on both sides.

<p align="center">
  <img src="screenshots/sharing-network.png" alt="Your PC and a family PC connect through the router inside your home network. A friend's PC connects through the internet and TCP port 47880, forwarded on the router. Every connection is encrypted." width="600">
</p>

**How sharing works** on the Sharing page opens the app's guide at this picture, drawn with your port.

## Set it up

1. Turn sharing on. It listens on port `47880` over HTTPS, and on UDP `47880` for devices looking for it. It refuses
   what arrives over a network Windows calls Public. The first time, Windows asks about the firewall: allow Private
   networks only.
2. Choose **Add person** and pick the folders they may see.
3. They install ReelCabin from the [latest release](https://github.com/feluminais/ReelCabin/releases). Windows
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
which the Sharing page shows under **Connection**. A VPN that Windows calls Public needs **Allow connections on Public
networks**, in the same place.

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

## What protects you

| Protection | How it works |
| --- | --- |
| Encrypted connection | HTTPS (TLS 1.2 or 1.3) with your PC's own certificate. A PC that joins remembers it and connects only to it, so nobody in between can read the traffic or pose as your PC. |
| Invites | Random, usable once, valid for 24 hours. Only a hash of the code is stored. |
| 6-digit codes | Valid for 10 minutes and 3 tries, and only from your own network. The code itself is never sent (J-PAKE). |
| Passwords | At least 10 characters, stored as salted PBKDF2 hashes. A new one is refused if it's a common password, a common word or the account's name with only digits and symbols around it, a short block repeated, or a run such as `1234567890`. 5 wrong tries lock a name for 15 minutes, and 20 lock an address for an hour. The Sharing page shows addresses with wrong passwords. |
| Devices | Each has its own token, which you can sign out. A device unused for 90 days is signed out, and changing a password signs out the other devices. |
| Your files | People see the folders you choose and can't change or delete files. Folder paths and your API keys stay on your PC. Hidden titles and files behind links that lead outside a folder are left out. |
| Discovery | Answers only your own network, and gives the library's name only while a code is showing. |
| Public networks | Connections and discovery over a network Windows calls Public are refused, unless **Connection > Allow connections on Public networks** is on. If Windows won't say what a network is, ReelCabin accepts the connection and the Sharing page says so. |
| New versions | Once a day ReelCabin asks GitHub for the latest release and announces a newer one on the status bar. |

## What can still happen

| Risk | What it means |
| --- | --- |
| Someone else uses an invite first | For a new person, whoever opens the invite chooses the password. **Activity** shows who joined. |
| A stranger gets in the way | Someone who can reach your PC can lock a name's sign-in, or use several addresses to fill every connection for a while. A locked name's signed-in devices keep working. |
| An old version stays installed | A new version may fix a security problem. ReelCabin installs nothing by itself. |
| A library you don't trust | A viewer's player opens the files the server sends. Connect only to someone you trust. |

## Staying safe

- When Windows asks about the firewall, allow Private networks only.
- Share only with people you know.
- Send each invite in a private chat, and cancel the ones nobody used.
- Use long passwords that you use nowhere else.
- Forward TCP port `47880` only if someone outside your home needs it. Never forward anything else for ReelCabin.
- Look through **Activity** and each person's devices now and then.
- Install a new version when the status bar announces one.
- Turn sharing off when nobody needs it.
