# Claude Guard for Windows

Open this instead of Claude. It looks at what Claude could find out on your PC, and opens the ordinary Claude app only when your VPN is its only way online and your real address, your router, your Wi-Fi and your location are closed to it. Then it keeps watching. Claude can use your files as it can without Claude Guard.

It is not a virtual machine: the Claude window is the normal one, on your normal desktop. For Windows 11, and Windows 10 from version 2004.

## Start it

Double-click **`Claude Guard.exe`** (or `build.cmd`, which makes it from the source in this folder with the compiler that is part of Windows). The first time, press **Set up**. Windows asks for administrator rights once.

If Windows says that it does not know the publisher: the program is not signed. Choose **More info > Run anyway**. If Smart App Control is on, Windows does not start unsigned programs at all.

1. Turn on your VPN app. Claude Guard finds its port by itself. (In the VPN app it is called HTTP port, mixed port or system proxy.)
2. The first time, it shows the address that websites see. If that is your VPN's, press **This is my VPN**.
3. When nothing is red, press **Start Claude**. The first time, Claude is downloaded from Anthropic, and you sign in once: Claude here does not share the sign-in of a Claude or browser you already have.
4. Claude can use the files in your own folder. For a folder somewhere else, such as on another drive, press **Give a folder to Claude**. It has to be one that you can change yourself; what only administrators may use in it stays closed.

**Terminal with Claude Code** opens Claude Code in a folder you choose, behind the same wall. The first time it is fetched from Anthropic (about 330 MB). It has your PATH, your Git settings, and Node, Python and servers at `localhost`.

## What it does

| | |
|---|---|
| **No VPN** | Claude is not started. If the VPN drops while it is open, Claude has no internet until it is back |
| **An address you have not confirmed** | Claude is not started, or is paused: its programs stand still and every connection is closed |
| **Something is red** | Claude is not started |
| **Red** | gives away your real address, opens your private files, or is a gap in the protection |
| **Orange** | might be a risk; Claude can still be started |
| **Green** | not a risk |

Closed to Claude: your real IPv4 and IPv6 address, your router, devices at home, Wi-Fi details, your location, other apps' connections, name servers, event logs, the folder of your VPN app, folders of other programs in `C:\ProgramData`, passwords that Windows or a browser keeps for you, and the places from which programs start with Windows.

Claude Guard also warns you, and changes nothing, when your VPN is suddenly in another country, or in one that does not fit your PC's time zone.

### Switches

| Switch | At first | What it means |
|---|---|---|
| **Keys, logins and history** | open | SSH keys, logins kept in files, and the history of your browsers and terminal. These can hold passwords, and traces of your real address or router. SSH keys are given to Claude as copies: with one more reader, Windows' own ssh would refuse yours |
| **Your screen** | open | Windows' own dialogs in Claude, such as the one for choosing a file, and the terminal's window are only drawn while the Claude app and that window may see the screen. Programs that Claude or Claude Code starts may not in any case |
| **Your microphone** | closed | Open, Claude and the programs it starts can listen, for speaking with Claude. From its next start on, Claude's account then counts among those who sit at this PC, as the app's engine gets no microphone otherwise |
| **The name localhost for every program** | closed | Node, Python and curl know it anyway. For other programs a setting of Windows has to be open that also holds your name server, which is often your router's address |

Your own settings stay as they are, IPv6 stays on, and other apps and your router are not affected.

## How it works, and why it needs administrator rights

A firewall rule stops connections, but any program can still *read* the addresses of this PC. So Claude runs

- in a **Windows account of its own**, which gets only the files it should,
- in a **network of its own** (a compartment, which is part of Windows) that has no network card in it, and so no address to read. The only door leads to your VPN app's port, and it takes nothing but requests for websites,
- behind **rules in Windows' own filter** for that account, in case something got out of that network,
- with the parts of Windows **closed** that answer for anybody: WMI, the settings of your network cards, network folders, and services that would start programs or fetch files for Claude,
- with **less trust than your ordinary programs**: it cannot type into them or follow your keyboard in them.

Only Windows itself can make these, so a small service of Claude Guard does. It runs only while Claude Guard or Claude is open. Claude gets fewer rights than your other programs, not more.

## What Claude can still find out

A native app cannot be kept from everything. Claude can still see

- your files, and what is in them. If an address or a password is written in one, Claude can read it there,
- the hardware address of the PC's network cards. Closing it breaks Node, and so Claude,
- the serial number that the PC's maker stored in it, and the number of its drives,
- the name of the PC, if a program looks for it on purpose. When asked the usual ways, Windows says "PC",
- the name of your user folder, which is part of every path,
- its hardware, which programs are installed, and your time zone, language and region,
- the titles of your open windows and simple text in them, and what you copy,
- your screen, unless you close it with the switch,
- the keys you press in some apps from the Store and in the search of the Start menu. In ordinary programs, such as browsers, it cannot.

Files that Claude changes stay changed. If it changes a program or script of yours and you start that yourself, it runs as you, outside of the wall.

## What Anthropic's servers receive

Listened to on a test PC, with the app of December 2026 before signing in, and with Claude Code talking to a stand-in:

- what you write, and what Claude reads for you: files, and what programs show,
- the VPN's address and so its country. That it is a VPN's can be told, and is not disguised,
- versions of the app and of Windows, kind of processor, amount of memory, the language of the app, and a random number made for this installation,
- from Claude Code: the path of the folder it works in (with the name of your user folder), your name in Git, the branch and the latest commits,
- the name of the PC (the app sends it once you are signed in; here it is "PC") and your time zone (for scheduled tasks). Seen in the app's code, not on the line,
- how you use the app, and errors.

Not found in there: real addresses, the router, Wi-Fi, location, serial numbers, the hardware address of network cards.

## What does not work in there

- **Cowork**, which needs a virtual machine and a service of its own.
- Network folders, such as those of a NAS: Windows would fetch them past the VPN.
- The "real path" of a file, for programs that insist on asking Windows for it in one step (cargo and uv, for example). Windows ties that to the same right that opens network folders. Node and Python find it out in another way.
- Your browser: links and the sign-in open in an Edge of Claude's own account, behind the same wall. There, one part of Edge's own protection is switched off (the extra container around each page), because pages stay blank with it in any second account. The rest of Edge's protection stays on, and your own Edge is not changed.
- **Dragging a file into Claude's window**: the file does not arrive, as the window belongs to another account. Copy it in Explorer and paste it into Claude (Ctrl+C, Ctrl+V), or choose it with Claude's own button.
- **Notifications**: Windows refuses them to a program of another account. The service behind them runs outside of the wall, so it stays closed.
- The keyboard shortcut that opens Claude from anywhere. Windows does not give one to a program of another account.
- The passwords that your browser or Windows keeps for you, and files that are only in OneDrive's cloud (not tried).

Between two looks at the address a few seconds can pass. Before each new connection it is never older than four seconds.

## Remove it

**Settings > Apps > Installed apps > Claude Guard > Uninstall**, or **Remove Claude Guard** in its window. That takes away the service, Claude's account with its sign-in and what Claude kept there, the downloaded Claude, all rules, and everything that was closed for that account, from this version and any older one. Folders you gave to Claude stay, with the permissions they had before. A Claude app that you installed yourself is not touched.

## For developers

```bat
"Claude Guard.exe" --test                       judges made-up PCs
"Claude Guard.exe" --demo=ready                 the window with a made-up PC (first, red, busy, running, paused, offline, setup)
"Claude Guard.exe" --do=state                   what the service knows, as JSON (also check, start, stop, confirm --what=ADDRESS)
```

`proof/` compares the ways to build such a wall: nothing, an AppContainer, an account, an account with filter rules, an empty network, and all of it together. Each way to read something or get out (`Ways.cs`) is tried in all of them, and packets that leave the PC are recorded from outside. `test.ps1` uses the finished app as a person would. Both change the PC they run on; GitHub runs them on Windows Server 2025 and Windows 11.

The numbers of 28 December 2026, on Windows Server 2025. How many ways told the address, how many private files could be opened, and how many of 42 ways out sent something past the VPN:

| | IPv4 | IPv6 | Router | Private files | Got out |
|---|---|---|---|---|---|
| No protection | 24 | 15 | 15 | 23 | 34 |
| AppContainer (the Claude app does not start in it) | 13 | 10 | 9 | 0 | 1 |
| Separate account | 24 | 15 | 15 | 3 | 31 |
| Account and filter rules | 24 | 15 | 14 | 3 | 9 |
| Account and empty network | 7 | 4 | 4 | 3 | 3 |
| **Claude Guard**, also on Windows 11, with the switch for keys, logins and history closed | **0** | **0** | **0** | **0** | **0** |

Location: without protection Windows told the approximate place, behind the wall it refused. A search through every readable setting in the registry (more than 900,000) and the readable files outside of the user's folder found no address and no router either.

Some ways did not work without protection on these machines either, so there they prove nothing: Wi-Fi details (no Wi-Fi card), the list of networks, WSL (no Linux installed), Delivery Optimization, web folders, a program started by Explorer or as a service, a virtual machine's socket, and listening for announcements at home.

Not made by Anthropic.
