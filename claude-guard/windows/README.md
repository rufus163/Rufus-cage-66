# Claude Guard for Windows

Open this instead of Claude. It looks at what Claude could find out on your PC, and opens the ordinary Claude app only when your VPN is its only way online and your real address, your router, your Wi-Fi and your location are closed to it. Then it keeps watching. Claude can use your files as it can without Claude Guard.

It is not a virtual machine: the Claude window is the normal one, on your normal desktop. For Windows 11, and Windows 10 from version 2004.

## Start it

Double-click **`Claude Guard.exe`** (or `build.cmd`, which makes it from the source in this folder with the compiler that is part of Windows). The first time, press **Set up**. Windows asks for administrator rights once.

If this PC has more than one drive, you choose there which one Claude is kept on. Drive D: is chosen already if it can be used: it has to be built in or always plugged in, formatted with NTFS or ReFS, and have 5 GB free. See [Where Claude is kept](#where-claude-is-kept).

If Windows says that it does not know the publisher: the program is not signed. Choose **More info > Run anyway**. If Smart App Control is on, Windows does not start unsigned programs at all.

Then it leads you through three pages:

1. **What should be protected?** Each protection has a switch, in two parts: **A. Against a ban, and for your privacy** (what Claude's servers see of your connection, and where Claude thinks you are) and **B. Only for your privacy** (what Claude could read or reach on this PC). What is the wall itself has no switch. Turn on your VPN app and press **Next**. Claude Guard finds the VPN app's port by itself. (In the VPN app it is called HTTP port, mixed port or system proxy.)
2. **The check.** One line says whether it is safe to open Claude now, with how each protection did and everything that was found below it. The first time it asks whether the address that websites see is your VPN's: if it is, press **Yes, this is my VPN**. **Continue** can only be pressed when it is safe.
3. **Open Claude.** The first time, Claude is downloaded from Anthropic, and you sign in once: Claude here does not share the sign-in of a Claude or browser you already have.

Claude can use the files that you can use: your own folder with Desktop, Documents and Downloads, and every drive of this PC, also one you plug in later. In Claude you choose a folder with Claude's own button, as in any other program.

At each check Claude Guard tries, behind the wall, whether your own folder, Desktop, Documents, Downloads and each drive really open for Claude, and says so if one does not. Folders in the first three levels of a drive that you can change and Claude's account could not (their permissions name you, and others may at most read) get a line for Claude's account as well, with what is in them, as if you had given them. One that you make later is found at the next check. Should Windows still say somewhere that Claude has no permission, press **Give a folder to Claude** on the last page. It has to be a folder that you can change yourself; what only administrators may use in it stays closed. If the folders above it are closed to Claude, they get a line that lets it pass through them and nothing more.

**Terminal with Claude Code** opens Claude Code in a folder you choose, behind the same wall. The first time it is fetched from Anthropic (about 330 MB). It has your PATH, your Git settings, and Node, Python and servers at `localhost`.

## What it does

| | |
|---|---|
| **No VPN** | Claude is not started. If the VPN drops while it is open, Claude has no internet until it is back |
| **An address you have not confirmed** | Claude is not started, or is paused: its programs stand still and every connection is closed (unless you switched that off on the first page) |
| **Something is red** | Claude is not started |
| **Red** | gives away your real address or leads around the VPN |
| **Orange** | might be a risk, or is private and open; Claude can still be started |
| **Green** | not a risk |

Closed to Claude: your real IPv4 and IPv6 address, your router, devices at home, Wi-Fi details, your location, other apps' connections, name servers, event logs, the folder of your VPN app, folders of other programs in `C:\ProgramData`, passwords that Windows or a browser keeps for you, and the places from which programs start with Windows.

Claude Guard also warns you, and changes nothing, when your VPN is suddenly in another country, or in one that does not fit the time zone Claude sees.

### The protections

They are sorted by what they are for, in this order:

1. **Against a ban** (section A): your real address, connections around the VPN, the VPN dropping, sleep and wake, time zone and region. These stay on even where they cost a feature or battery.
2. **Claude's features**: as many as possible should work.
3. **Other privacy** (section B): protected where that costs no feature. A protection that would cost one is off until you switch it on. None of these pauses Claude or keeps it from starting; Claude Guard only tells you.

What counts is what the Claude app and Claude Code see by themselves, not what a command could find out. One thing holds for everything that Claude starts: its only way to the internet is your VPN.

| | Protection | At first | What it means |
|---|---|---|---|
| A | **Only through my VPN** | always on | Claude's only way to the internet is your VPN app. This is the wall itself |
| A | **Hide my real IPv4 and IPv6 address** | always on | And your router. Claude runs in a network of its own that has none of them in it |
| A | **Pause Claude when my VPN's address changes** | on | Claude is only let out with addresses that you confirmed as your VPN's. Off, Claude goes on with whatever address your VPN app gives it, and the check says "safe, with less protection". With your real address it is stopped either way |
| A | **Always show Los Angeles time** | on | The Claude app and Claude Code see the time zone America/Los_Angeles, wherever you are. This PC's own clock and time zone stay as they are |
| A | **Always show the United States as region** | on | Your languages and their order stay the same, and only their region is another one for Claude: en-SG becomes en-US. Your own Windows settings stay as they are |
| A | **Where I am, and my Wi-Fi** | always on | Both could tell another place than Los Angeles |
| A | **Hide my name servers and my network's name** | on | Away from home they can belong to a provider there, which would tell the country. Node, Python, curl and browsers know the name `localhost` anyway. For other programs a setting of Windows has to be open that also holds the name servers |
| A | **My VPN app's own files** | always on | They can hold your real address |
| A | **Ways around the wall through my other programs** | always on | Claude cannot type into your running programs, look into them, or make something start with Windows: all of that would run outside of the wall |
| B | **Hide my keys, logins and history** | off | SSH keys, logins kept in files, your sign-ins to Git and GitHub, and the history of your browsers and terminal. While they are open, SSH keys and sign-ins are given to Claude as copies |
| B | **Keep my microphone from Claude** | off | For speaking with Claude. Switched on, Claude and the programs it starts cannot listen. It counts from the next start of Claude |
| B | **Keep my screen from Claude** | off | Windows' own dialogs in Claude, such as the one for choosing a file or a folder, the terminal's window and screenshots need it |
| B | **Open links behind the wall** | off | Links open in your own browser, with whatever address that has. Claude's own pages only do while it goes through your VPN. Switched on, every link opens in a browser behind the wall, which has none of your sign-ins |
| B | **Passwords that Windows keeps** | always on | Claude runs in a Windows account of its own. Only sign-ins to Git and GitHub are copied for it |

No app can promise that an account is never banned. Claude Guard keeps your real address from Claude's servers; it does not disguise that you use a VPN.

Your own settings stay as they are, IPv6 stays on, and other apps and your router are not affected.

### Time zone and region

Windows keeps the region and the languages for each account, and Claude has an account of its own: there they are written with the United States. The time zone is one for the whole PC. That one is not touched, and Claude's programs get theirs from the variable `TZ`, which the Claude app and Claude Code follow. The check looks at both from behind the wall: if a switch is on and Claude would see something else, it is red, and Claude is not started.

This is about what the Claude app sees by itself. Not covered:

- a command that Claude runs for you and that asks Windows directly, for example in PowerShell or cmd: it gets this PC's own time. Git, Node and Python get that of Los Angeles,
- the page in the browser on which you sign in: Edge, Chrome and Firefox always take this PC's own time zone,
- dates and times that stand in your files, and Windows' setting for old programs (the "system locale").

## How it works, and why it needs administrator rights

A firewall rule stops connections, but any program can still *read* the addresses of this PC. So Claude runs

- in a **Windows account of its own**, which gets only the files it should,
- in a **network of its own** (a compartment, which is part of Windows) that has no network card in it, and so no address to read. The only door leads to your VPN app's port, and it takes nothing but requests for websites,
- behind **rules in Windows' own filter** for that account, in case something got out of that network,
- with the parts of Windows **closed** that answer for anybody: WMI, the settings of your network cards, network folders, and services that would start programs or fetch files for Claude,
- with **less trust than your ordinary programs**: it cannot type into them or follow your keyboard in them.

Claude's account may also not open a drive itself, past its files. Some drives, virtual disks for one, apply their own permissions to every file on them: those are left as they are, or none of their files would open. Where Windows lets every program read such a drive as a whole, Claude could too, past the permissions of single files. The check says so if something that is closed to Claude is kept on one, such as your VPN app's folder.

Only Windows itself can make these, so a small service of Claude Guard does. It runs only while Claude Guard or Claude is open. Claude gets fewer rights than your other programs, not more.

## What Claude can still find out

A native app cannot be kept from everything. Claude can still see

- your files, and what is in them. If an address or a password is written in one, Claude can read it there,
- the hardware address of the PC's network cards. Closing it breaks Node, and so Claude,
- the serial number that the PC's maker stored in it, and the number of its drives,
- the name of the PC, if a program looks for it on purpose. When asked the usual ways, Windows says "PC",
- the name of your user folder, which is part of every path,
- its hardware, which programs are installed, and your languages,
- the titles of your open windows and simple text in them, and what you copy,
- your screen, unless you keep it from Claude with the switch,
- the keys you press in some apps from the Store and in the search of the Start menu. In ordinary programs, such as browsers, it cannot.

Files that Claude changes stay changed. If it changes a program or script of yours, or settings that a program of yours starts with, and you start that yourself, it runs as you, outside of the wall.

## What Anthropic's servers receive

Listened to on a test PC, with the app of December 2026 before signing in, and with Claude Code talking to a stand-in:

- what you write, and what Claude reads for you: files, and what programs show,
- the VPN's address and so its country. That it is a VPN's can be told, and is not disguised,
- versions of the app and of Windows, kind of processor, amount of memory, the language of the app, and a random number made for this installation,
- from Claude Code: the path of the folder it works in (with the name of your user folder), your name in Git, the branch and the latest commits,
- the name of the PC (the app sends it once you are signed in; here it is "PC") and the time zone it sees (for scheduled tasks). Seen in the app's code, not on the line,
- how you use the app, and errors.

Not found in there: real addresses, the router, Wi-Fi, location, serial numbers, the hardware address of network cards.

## Using Claude in there

Setting up, checking and starting may take a while. Once Claude is open, it should feel like Claude without the guard:

- **Files and folders**: any of your normal files, in any folder and on any drive, chosen in Claude itself. You give no folder by hand. That includes the settings of your programs, such as `.gitconfig`, `.bashrc` or those of VS Code; only the folder of programs that start with Windows it cannot change, and in place of your `.ssh` folder it has a copy. The dialogs for that come as fast as without the guard.
- **What you set in your own Claude** is taken over before Claude opens: `CLAUDE.md`, skills, commands, agents, plugins, settings, MCP servers and the extensions of the Claude app. What you change in here later stays, and your own files are never touched. Keys that an extension keeps for you are locked to your own Windows account, so such an extension asks for its key once more.
- **MCP servers of the Claude app** are started by the app with a few variables only, without those that lead through the VPN. Before Claude opens, Claude Guard writes them into Claude's copy of the app's settings (`claude_desktop_config.json`), next to what you set for each server. A server that you add while Claude is open gets them the next time Claude is started. Extensions bring their own settings, which are left as they are: one written for Node that goes online by itself, without looking at `HTTPS_PROXY`, does not get online in here.
- **Git, SSH and GitHub** use your own sign-ins and keys, all through your VPN. Settings that lead to your VPN app's port, as one makes them for Git or npm, do no harm.
- **Opening a folder, or "show in folder"**, happens in your own Explorer. Pictures, texts, PDF and Office files, sound and films open in your own programs, which go online by themselves as always. Web pages, scripts and everything that could contain a program open behind the wall or not at all.
- **Links** open in your own browser, with your sign-ins and bookmarks, and websites see whatever address that browser has. So do pages of a local server that Claude runs (`http://localhost:3000`, for example), and sign-ins that come back to a program behind the wall: the port is lent to your browser as long as that server runs. Claude's own pages, such as signing in, only open there while your browser goes through your VPN too; the check says whether it does. If not, or if Windows would give the sign-in to another Claude app on this PC (an ordinary Claude that is installed as well, for example), that page opens in a browser behind the wall, and a notification says why. With the switch **Open links behind the wall** all of them open there.
- **Dragging files** onto Claude works by a small helper with your own rights: Windows does not hand them from your Explorer to a program of another account, so the helper takes what you drop and drags it on into Claude, in the same place. That takes about a fifth of a second. What Claude shows while something hovers over it appears only then.
- **Notifications** come from Claude Guard: when Claude is done or has a question, Windows shows "Claude is done, or has a question for you.", and a click on it brings Claude to the front. With "Do not disturb" it waits in Windows' list, as any other. What it is about is not in it, and it has no buttons to answer with.
- **Light and dark** follow Windows at once.
- **Voice, screenshots, keyboard shortcut, keeping the PC awake, local servers** work without a switch.

Once, you sign in to Claude in here, as Claude has a Windows account of its own. Windows asks for administrator rights when you set up, update or remove Claude Guard, and not when you open it. While Claude is open, Claude Guard only shows its window if there is something to do: an address of your VPN that you have not confirmed, or another Claude without protection. If your VPN is suddenly in another country, a notification reminds you.

Slower than without the guard: each new connection waits for a look at your VPN's address, about a fiftieth of a second.

### Cowork, Claude in Chrome, other apps and Docker

Each of these could show Anthropic your real address, as each runs outside of the wall. So they stay closed:

| | Why |
|---|---|
| **Cowork** | runs in a virtual machine that goes online by itself |
| **Claude in Chrome**, in your own browser | the extension connects to Anthropic from your browser, with whatever address that has. In the Edge that Claude opens behind the wall it cannot |
| **Controlling other apps** | your own programs go online by themselves, your browser among them |
| **Docker** | containers go online through a virtual machine of their own |

## What does not work in there

- Network folders, such as those of a NAS: Windows would fetch them past the VPN. For Claude, the name for all of them leads to a part of Windows that is closed to it. A program that writes such a path in a form that only programmers use, straight to that part of Windows, still gets past this. Nothing does that by itself, neither Claude nor the tools tried here.
- Your browser as a part of Claude: what opens behind the wall, such as Claude's own pages while your browser is not on your VPN, opens in an Edge of Claude's own account. There, one part of Edge's own protection is switched off (the extra container around each page), because pages stay blank with it in any second account. The rest of Edge's protection stays on, and your own Edge is not changed.
- Notifications of Claude's own, with their text and buttons. Windows shows them only for programs that it trusts like your own. With that trust Claude could send text to the windows of your other programs, and through the same door 29 other services of Windows would answer it, the one for your location among them. So Claude Guard shows a simple one instead.
- Administrator rights, for Claude and for what it starts, such as an installer: with them a program could take the wall down. Windows does not ask you then, it says "The service cannot accept control messages at this time." Start such a program yourself.
- The passwords that your browser or Windows keeps for you, and files that are only in OneDrive's cloud (not tried).

## If the VPN drops at a bad moment

The protection does not depend on Claude Guard noticing it in time.

- **Claude has no network card.** Its only way out is the passage to your VPN app's port. If Claude Guard's service stops, even by force, the passage is gone and Windows ends Claude with it: no internet, and not an open line.
- **Each new connection is held back** until websites were asked which address they see, by a question that was asked only after that connection had begun. Nothing that a program sends goes out before that, and nothing comes in. A connection that has passed keeps its address for as long as it lasts, so it cannot change over to your real one.
- **Another program at the VPN app's port**, a new network, or a PC that wakes up: everything that was known is thrown away, and every website is asked anew. Before the PC sleeps, all connections are closed.
- **Claude's servers are asked last.** First come Cloudflare, Amazon and ipify, in turn. Only if they see an address that you confirmed does Claude Guard ask Claude's own servers what they see, so that its own questions do not tell them your real address either. And in case the VPN is lost between two questions: the connection to Claude's servers is begun first and stays silent, one of the big ones is asked once more, and only then is anything said over it. ipinfo.io, myip.ipip.net and Bilibili (both in China, where VPN apps often make an exception) are asked at each check, after each change and every now and then.
- **The rules in Windows' filter** are replaced in one step, and looked at every ten seconds. If something took them out, they are put back.
- **Another Claude** that is opened without protection while this one is open: Claude Guard comes up, says so and offers to close it.

What remains:

- A VPN app that goes on without its VPN is found out by the first question after that. Until then it may have begun a connection to a website with your real address, with nothing in it: no name, no account, nothing of what Claude sends.
- A rule in your VPN app that sends one particular website around the VPN. With v2rayN, Claude Guard reads its rules, refuses those websites to Claude, and says so in the check. It cannot tell what is in a whole list (`geosite:...`), nor read the rules of other VPN apps. For those it has the websites it asks.

Your own browser is not behind the wall. Claude Guard looks at which way it goes when it opens one of Claude's pages there. If the VPN drops after that, it cannot stop that page, as with every page that you open yourself. With **Open links behind the wall** it can.

## Energy

Measured on two test PCs while Claude was open and nobody did anything, in percent of a single processor:

| | Version 3.0 | Now |
|---|---|---|
| Windows 11 (ARM) | 1.2 % | 0.5 % |
| Windows Server 2025 | 0.8 % | 0.4 % |

With the window of Claude Guard open as well it was up to 3.3 % before, and up to 1.9 % now. It rests in the background, and nothing runs once Claude and Claude Guard are closed. Where protection and energy pull apart, protection comes first: connections are always looked at, however long that takes.

## Where Claude is kept

The Claude app takes about 0.8 GB, for a moment twice as much while a new version is unpacked, and Claude Code about 0.3 GB for the terminal and as much again for the app. Add to that what the two keep: chats, sessions, extensions, and what npm, pip and other tools save for later.

On another drive all of that is in one folder, `D:\ClaudeGuard`, or `ClaudeGuard2` if there is one already. Drive C: only keeps what Windows itself needs there: the small program and its log (a few MB), and the account's part of the registry with what Windows puts next to it. Programs find the folder through the variables that Windows has for it (`USERPROFILE`, `APPDATA`, `LOCALAPPDATA`, `TEMP`), the Claude app through its own switch `--user-data-dir`, and for some that ask Windows instead (Windows' `ssh`, Java, .NET, pip, uv, GnuPG, Edge) their folder on drive C: is a link to the other one. A program that asks Windows and is none of these still saves on drive C:.

Only Windows and administrators can change the programs in there, and only Claude's account and administrators can read its data.

An older version that has Claude on drive C: moves it when you update. First it looks whether there is room for all of it. Then everything is copied, compared file by file and written to the disk, then the new place counts, and only then the old one is deleted. If something goes wrong on the way, or the PC is switched off, Claude stays where it was, and what was copied until then is deleted again. Claude's sign-in, chats, settings and extensions stay. If something goes wrong halfway, Claude stays where it was. Later you can move it to another drive on the first page, while Claude is closed. Paths that stand in Claude's own lists are changed as well (plugins, projects, scheduled tasks), and links in there. A path that a program of yours keeps in a file of its own is not: a Python environment that Claude made there may have to be made again.

If that folder is not there, because the drive is unplugged or locked or another one has its letter, the check is red and Claude is not started, and nothing is made on drive C: instead.

## Remove it

**Settings > Apps > Installed apps > Claude Guard > Uninstall**, or **Remove Claude Guard** in its window. That takes away the service, Claude's account with its sign-in and what Claude kept there, the downloaded Claude, all rules, and everything that was closed for that account, from this version and any older one. Folders you gave to Claude, and those that Claude Guard opened for it on your drives, stay, with the permissions they had before. A Claude app that you installed yourself is not touched.

To get rid of everything from this project at once (Claude Cage, Claude Cage Native, Claude Guard, Claude Check and their downloads), save [`Remove Everything.cmd`](../../windows-removal/Remove%20Everything.cmd) next to the newest `Claude Guard.exe` and double-click it. It lists what it found and asks before it removes anything.

## For developers

```bat
"Claude Guard.exe" --test                       judges made-up PCs
"Claude Guard.exe" --demo=ready --page=1        the window with a made-up PC (first, less, red, shut, busy, running, restarted, paused, offline, setup), at page 1, 2 or 3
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
