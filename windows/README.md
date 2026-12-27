# Claude Cage for Windows

Claude Desktop, Claude Code and Chrome (with the Claude extension), sealed off on your PC. Everything inside reaches the internet only through your proxy, sees a made-up computer instead of yours, and stays offline until every safety check has passed.

There are two apps, and both are installed. They show the same cage, with the same logins and files, so use whichever you like:

- **Claude Cage Native** is only Claude, in an ordinary Windows window. File dialogs, notifications and downloads are Windows' own.
- **Claude Cage** is a full Linux desktop in a window, where you can install and run other programs too.

In both, Claude reads and changes your real files, on this PC and in OneDrive. A filter stands in between, which leaves out what would say who you are, and your passwords and keys.

Only one of them can show the cage at a time; with both open, **Show It Here** switches.

A native Windows version of [jidouqie/goldcage](https://github.com/jidouqie/goldcage): no Docker Desktop, no batch files, no browser tab. It has its own windows, its own small engine and one command, `claudecage`. Its old name, `goldcage`, keeps working.

## You need

- Windows 11, or Windows 10 22H2, any edition, with about 15 GB of free disk space
- A VPN or proxy app that offers a **local port** (SOCKS5 or HTTP). VLESS, VMess, Trojan and Shadowsocks apps have one, usually under "local port", "SOCKS port", "mixed port" or "inbound". `ssh -N -D 1080 you@your-server` works too. Without one the desktop starts but stays offline, on purpose. The app does not need "allow LAN".

Set your VPN app to its **global** mode. In "rule" or "bypass" mode the app itself sends some sites over your normal connection, and Claude Cage cannot stop that. The check notices it, and stays locked.

## Install

Download this repository (**Code > Download ZIP**), unpack it, and connect your VPN. Then double-click **`install.cmd`** in the `windows` folder, or run it in a terminal:

```bat
windows\install.cmd
```

It asks you to confirm your VPN's port. If your PC has no WSL 2 yet, which is Windows' own support for Linux, it asks to install that; Windows then wants your permission and one restart (choose Restart, not Shut down), and setup goes on after it. Everything else it fetches itself, through your VPN, and checks: a small Linux system with Docker, Claude, Claude Code and Chrome. Then it puts both apps in the Start menu.

Nothing else needs an administrator, except the [native commands](#native-commands-off-until-you-turn-them-on) if you turn them on. Everything is in `%LOCALAPPDATA%\ClaudeCage`. The apps and the command are compiled on your PC from the source in [`app`](app), by the C# compiler that is part of Windows.

**For a newer version**, download the ZIP again and run its `install.cmd`. Your files, logins and apps stay. An app that is open closes meanwhile and comes back at the end. Later you can also choose **Help > Install Update...** in either app.

**To remove it**, double-click **`remove.cmd`**, or run `claudecage uninstall`. It lists everything Claude Cage has put on your PC, of any version, and asks once. Then it deletes all of it: the apps, the engine with Claude and Chrome in it, and with them your login there and the kept versions of your files, its settings and its command. Your own files stay as they are; the folder it shared with your PC goes to the Recycle Bin.

## Use

### First the check

Both apps open with a page that checks everything, which takes some seconds. Until all of it has passed, nothing in the cage can go online: not Claude, not Chrome, nothing else. That lock is in the gateway, outside the desktop, so no program in there can open it.

From the inside, the check tries to get around your VPN, reach your network, talk to Windows, read things about your PC and break out, and it looks at what Chrome tells websites. Then it asks five websites in different countries where they see you. The first time, you are asked whether that is your VPN; to show you the difference, your PC then also asks ipinfo.io for its own address. After that:

- **Ready**, with a green shield: everything passed. The page shows where websites see you.
- **Locked**: something did not pass. It is at the top of the list, with what to do. **Check Again** when it is fixed.
- **Paused**: your VPN stopped answering while you were working. The cage is cut off, and goes on by itself when the VPN is back.

If your VPN moves to another country or company, or turns out to be off, it locks and checks again. An open app looks at once when your PC wakes up or changes networks; otherwise it is looked at every 25 seconds. So if your VPN app keeps its port open and lets traffic out directly when you switch it off, websites could see your own address for up to that long. A VPN app with a kill switch closes that gap. The cage's clock follows your VPN's location, unless you set it yourself.

The websites asked are ipinfo.io, Cloudflare, Amazon, ipify.org and one in China, myip.ipip.net (and ipwho.is if ipinfo.io does not answer); the one in China finds VPN apps that send some sites around the VPN. They see your VPN's address like any site you visit. No check can see what you type, the accounts you sign in to, or what your VPN company records.

### Claude Cage Native

The sidebar has Claude, Claude Code (which opens in your own terminal), a browser for signing in and looking things up, and **My PC**, with what Claude changed. Quitting stops the cage and frees its memory; **File > Quit and Keep Claude Running** does not.

- **Files.** When Claude or the browser asks for a file or a folder, Windows' own dialog opens, and Claude gets the file itself, in its place. From where the filter does not reach, such as a network drive, only a copy goes in. You can also copy files in Explorer and press Ctrl-V, or drop them on the window.
- **Downloads** from Claude go straight to your own Downloads folder, marked as from the internet, so Windows checks programs before they start. **File > Ask Where to Save** asks each time instead.
- **Notifications** are Windows' own. A click brings you to the program they came from.
- **Microphone:** off until you choose **Cage > Microphone**, or a program such as Claude's voice input asks and you choose Allow.

### Claude Cage, the desktop

**Open Desktop** on the first page. Shortcuts such as Ctrl-C, Ctrl-T and Ctrl-W go to the desktop; F11 is full screen. Closing the window stops the video stream; your apps keep running. The Desktop menu has the rest, and **Safety Page** brings you back to the shield. The microphone is off until you allow it there.

The green shield in the bar of the desktop, **Safety Check**, shows the same checks from in there, and what websites learn through Chrome. **Desktop > What Claude Changed on My PC** is the page about your files.

### Your files, and what Claude does not get to see

Your user folder, with OneDrive, is in the cage as `/home/me`. There is no copy and nothing to connect. A small program on your PC stands in between: whenever something in the cage wants to look at, read or change a file, that program answers, and it leaves out what would say who you are:

- **What Windows and your apps keep about you is not there at all:** AppData (with your browsers, mail and messages), the registry, contacts, favorites, settings in names that start with a dot, shortcuts, and leftovers such as `desktop.ini`. Nor is your account name, the size of your disk, or the company in the name of a OneDrive folder.
- **Passwords and keys are locked.** Claude sees that a `.env` file, a private key, a password database or an Outlook data file is there, but not what is in it. The same goes for text with a known kind of key in it, or with this PC's serial numbers. The window tells you when Claude wanted one of them, and **My PC > Kept From Claude** lets you share it.
- **Git's own folder is locked** in projects you already have, as it holds your name, your e-mail address and the project's whole past. Share it there if Claude is to look at the history or commit.
- **Photos do not say where they were taken.** Videos are not changed, and may.
- **Nothing that runs by itself gets in.** If Claude changes a file that Windows or your editor would run unasked, such as `.vscode/tasks.json`, a PowerShell profile or a Git hook, it works with its own version until you choose **Use Claude's Version**. Shortcuts (`.lnk`, `.url`) never reach your PC, as one can make Windows connect to a stranger's server past your VPN just by being shown. Programs and scripts Claude writes are marked as from the internet, so Windows asks before they start.
- **Everything can be undone.** **My PC > What Claude Changed** lists what it changed, created, moved or deleted. The versions from before are kept for 30 days, up to 20 GB, and those of the last three days in any case.

**Folders on other drives** are not in the cage until you choose one with **My PC > Other Folders > Add a Folder...**, or in one of Claude's own dialogs. Windows' folders, programs and other people's files cannot be added.

What this cannot do: Claude reads what is in your other files, and what it reads goes to Anthropic, as with any use of Claude. If a document has your name or address in it, Claude can read that. The check for keys knows many kinds, not all.

If you would rather decide folder by folder, switch **File > Claude Works in All My Files** off (`claudecage pc off`). **Open Folder...** then connects one at a time. Claude gets a copy, and a program on your PC carries every change across, both ways, usually in a fraction of a second. Passwords, keys and Git's own files are not copied at all then, and if Claude deletes a large part of a folder at once, you are asked before anything goes in yours.

Folders with parts that belong to one system, such as `node_modules` and `.venv`, are separate on each side in both cases; run `npm install` on both.

If Windows says that it blocked `goldcage.exe` from changing a folder, "Controlled folder access" is on. Allow the program in Windows Security, under **Virus & threat protection > Ransomware protection**; the app says so too.

### In the terminal

Open a new one after installing:

| | |
|---|---|
| `claudecage claude` | Claude Code in your own terminal, running inside the cage, in the folder you are in |
| `claudecage check` | every check, and the lock |
| `claudecage vpn` | the VPN you confirmed. `vpn forget "AS20473 US"` takes one back |
| `claudecage pc off` / `on` | whether Claude works in all your files |
| `claudecage sync add FOLDER` | with that off: let Claude work in one folder; also `list`, `log NAME`, `undo NAME ID`, `remove NAME` |
| `claudecage files` | the shared folder, in Explorer |
| `claudecage apps` | the apps you added |
| `claudecage update` | update Claude Desktop, Claude Code, Chrome and the apps you added |
| `claudecage native on` | let Claude run commands on Windows itself |
| `claudecage gpu on` | let the cage use your NVIDIA graphics card |
| `claudecage profile new work` | a second desktop with its own logins, folder, proxy and identity |
| `claudecage backup` / `restore FILE` | logins, settings and your app list, in one file. Desktop, Documents, Downloads and Pictures are not in it: they are on the PC |
| `claudecage help` | everything else |

### The shared folder

`C:\Users\Public\cage` on the PC is `/workspace` in the cage, without a filter in between. Only your account can open it. While Claude works in all your files, the cage's Desktop, Documents, Downloads and Pictures are your own ones. With that off, they are folders in the shared one, where you also find what was saved in them before. A shortcut or other file that would make Windows connect somewhere just by being shown gets `.blocked` added to its name.

It is not in your own user folder because its path can be seen inside, and that would give away your account name. `claudecage config WORKSPACE D:\cage` picks another one.

### Your apps

Install what you like in the desktop's terminal: `sudo apt update`, then `sudo apt install NAME`, or `sudo apt install ./file.deb` for a downloaded one. 32-bit programs do not run, see below.

An update replaces the Linux system, then brings back your logins and settings, the apps you installed with `apt` or `dpkg`, and files you put anywhere else, such as `/opt` or `/usr/local`. Not kept: `/tmp`, changes to system settings in `/etc`, and databases of server programs in `/var/lib`.

## What is protected

- **Internet address.** The engine has no network card. Its only way out is a pipe to `goldcage.exe`, which connects to your proxy and to nothing else. If the proxy stops, or `goldcage.exe` does, so does the traffic. Inside, a separate gateway container adds a firewall of its own that goes up before the desktop starts, and is locked until every check has passed. The permission runs out by itself every 100 seconds and is renewed only while websites still see your VPN. DNS goes through the proxy too, IPv6 is off, and Chrome's WebRTC cannot reveal another address.
- **Your PC.** Programs see a random machine ID, a neutral host name, US English and Los Angeles time. No serial numbers, Wi-Fi names, network addresses or account name.
- **Your files.** The cage never holds your disk. Every single request for a file is answered by a program on your PC, which knows what to leave out; see [above](#your-files-and-what-claude-does-not-get-to-see).
- **Your drives.** An ordinary Linux in WSL can open `C:` and start Windows programs. This one is set up without either, and programs in the desktop cannot use the Hyper-V sockets that lead to them. Blocking those for certain is why 32-bit programs do not run.
- **Your network.** The desktop cannot reach your router, other devices, or anything running on the PC.
- **The windows.** They have a random password, and the cage listens only on this PC. The page in them cannot contact any other address, and receives your clipboard only when you press Ctrl-V.

Some things still show: that it is Linux in a container on WSL, and so on a Windows PC; the processor's model, the number of cores and amount of memory; and whatever you type or sign in to. Your account, payment details and habits are yours to manage. The time zone follows your VPN. For the language of your VPN's country: `claudecage config CAGE_LANG de_DE.UTF-8`.

All Linux systems in WSL share one virtual machine. If you use others, someone who controls one of those could look into this one.

Three things do not go through your proxy: Windows' own download of WSL, the question to ipinfo.io for your PC's own address, the first time it asks whether the other one is your VPN, and, if you turn native commands on, Windows' own download from Microsoft of the certificates of well-known authorities it did not have yet.

## Speed

- **Picture.** The windows ask for as many pictures a second as your monitor shows, up to 240, and get them only while something moves. Your graphics card draws them in the window. In the cage there is none unless [you allow it](#your-graphics-card-off-until-you-turn-it-on): programs draw and the picture is encoded on the processor. Encoding uses many cores, drawing a page mostly one, so a large window on a 4K screen is the hardest: on a small server with four cores, scrolling text ran at 81 pictures a second in 2560x1440 and 50 in 3840x2160. A fast desktop processor does better. Web pages with heavy 3D are slow.
- **Processor.** Programs in the cage run on the real one and can use every core. Windows is told not to slow Claude Cage down to save power.
- **Memory.** WSL may use up to half of it. With 16 GB or more, setup offers to raise that to three quarters, and `claudecage tune` does so later. It is taken only when needed and given back when the cage stops.
- **Files.** Large files go through the filter at more than a hundred megabytes a second. Many small ones are slower, as Windows is asked about every single one: on that small server, making 500 files and putting them in Git took 11 seconds. For projects with thousands of them, the cage's own home folder, `~`, is much faster.

### Your graphics card (off until you turn it on)

With an NVIDIA card, `claudecage gpu on`, or **Use My Graphics Card** in the menu Cage or Desktop, lets the cage use it. The card then encodes the picture, which leaves the processor to Claude and helps most on a 4K screen, and draws pages with 3D. Ordinary pages are still drawn by the processor: Chrome has no way to use the card for them in here without losing its smooth scrolling.

- **What it costs.** The card has an ID number that never changes, and any program in the cage can ask for it. Windows has no way to hide it. Websites, Claude's too, can see the card's model. And programs can reach Windows' graphics driver, which they otherwise cannot: a fault in it could be a way out of the cage.
- **What stays hidden.** Of Windows' drivers, only the card's own are in the cage, as the names of the others would tell what your PC is made of. The tools that print the card's ID are left out.
- Claude Cage tries the card right away, and takes it out again if neither works. `claudecage gpu` says what the card does at the moment.
- The Safety Check names the card while it is allowed, and alarms if it can be reached without that.
- This has been tested with a stand-in, not with a real card.

### Native commands (off until you turn them on)

The cage already uses the real processor, so for speed you do not need these. They are for work that needs Windows itself: .NET, MSBuild, `.exe` files. `claudecage native on` lets Claude run commands there with `hostrun`, in a sandbox that allows the shared folder and your proxy, nothing else. Before switching it on, Claude Cage tries to break out of that sandbox, and leaves it off if anything gets through.

- The sandbox is Windows' own AppContainer in its strictest form, which starts out with no access at all. What ordinary tools need is opened for it from [a short list](app/Doors.cs), so the PC's serial numbers and name, Windows' machine and product IDs, network addresses and account names stay hidden. Windows asks for your permission for that, once.
- For this, `claudecage native on` adds the folder `C:\Program Files\Claude Cage` and a task called Claude Cage to Windows' Task Scheduler, which sets the sandbox up again after a restart. `claudecage native off` removes both and takes the permissions back.
- Those commands can see the Windows version, the programs installed for everyone, the processor and the time zone. They have a network of their own with nothing in it, so they reach neither your home network nor servers running on this PC, and cannot see your network cards. Windows' own DNS and DHCP services, which would ask your home network on a program's behalf, are closed to them as well.
- **Two numbers stay readable, and Windows has no way to hide them:** the drive's volume number and your account's number (its SID, which contains one for this installation of Windows). A program that looks for them can recognise this PC by them until Windows is installed anew. If that matters more than native commands, leave them off; nothing in the desktop can see either.
- They see the shared folder as drive `W:`.
- Names are not looked up in there; the proxy does that. Even `localhost` is a name to Windows, and it looks it up only for programs that may also read the PC's name and your provider's. Node, Python, Java and curl know it by themselves; with other programs write `127.0.0.1`.
- They can use programs that are installed for all users. Claude cannot install any for all users; it can put its own in the shared folder.
- Git Bash and other MSYS or Cygwin programs do not start in there. Shell scripts are better run in the desktop anyway.
- `claudecage native gpu on` opens what the graphics card's drivers need. NVIDIA cards tell their own ID number to any program that asks, so Claude Cage insists on this setting if it finds that to be so.
- HTTPS works in there for programs that bring their own, such as Node, Python, Git, Java and Go. **.NET with NuGet, PowerShell and others leave it to Windows, and need `claudecage native trust on`.** The part of Windows that does it is also the one for signing in, so that makes the sandbox less strict: programs can then learn your account's and this PC's name, and one that sets out to can have Windows look up or contact a server over your normal connection, past the proxy, which would show it your real address. Off, a program can do neither.

## If something is wrong

- **"Locked" although the VPN is on:** the top line of the list says what did not pass. With an app that has "rule" and "global" modes, choose global. You said No to your own VPN by mistake? **But That Is My VPN** puts it right.
- **No internet inside:** `claudecage status` says whether the proxy answers and whether the cage is locked. Changed ports? `claudecage config PROXY 7890`.
- **Does not start:** `claudecage logs`. If the engine itself will not start, its log is `%LOCALAPPDATA%\ClaudeCage\engine.log`; what went wrong in the apps' windows is in `window.log` there.
- **"Windows has to restart":** choose Restart. Shut down often only hibernates Windows, which is not enough. Then turn on your VPN and run `claudecage setup`, if it has not started by itself.
- **"Not allowed to run virtual machines":** turn on virtualization (Intel VT-x, or AMD-V / SVM) in the PC's BIOS or UEFI settings.
- **A web app in the desktop needs something on your PC**, such as a local model on port 11434: `claudecage config HOST_PORTS 11434`. That opens only this port.
- **Too big, too small or blurry:** `claudecage config SCALE 1.5`, the same as the display scale in Windows' settings (1, 1.25, 1.5, 1.75 or 2).
- **Smart App Control blocks it:** that Windows 11 feature refuses programs without a paid signature, and these are made on your PC without one.
- **"Connecting..." stays on the page about your files:** `claudecage logs`, or **Cage > Show Log**, says why. Until then Claude gets copies of the files you choose.

## Different from the original's Windows scripts

- No Docker Desktop, and no `sshd` or open firewall port on the PC. The original installs both and gives Claude an unrestricted shell on Windows by default. Here that shell is off, and sandboxed when you turn it on.
- The network is absent rather than redirected, and your proxy app can stay on 127.0.0.1.
- Chrome keeps its own sandbox. The window has a password. Nothing goes online before the safety check has passed.
- Claude Cage Native, without a Linux desktop, and the filter that lets Claude work in your own files.
- Not included: wallpapers, and forging the serial numbers of another PC maker. The PC's own never reach the desktop, so there is nothing to forge.

## How it fits together

| | |
|---|---|
| `install.cmd`, `remove.cmd` | compile `goldcage.exe` and let it do the rest |
| `app/` | the command (`Goldcage.cs`, `Engine.cs`), the Windows end of the pipe (`Relay.cs`), the lock (`Lock.cs`), the filter for your files (`Direct.cs`, `Reach.cs`), the layer for single folders (`Sync.cs`), what both leave out (`Rules.cs`, `Disk.cs`, `Photos.cs`), removing it all (`Removal.cs`), both windows (`Window.cs`, `Home.cs`, `Look.cs`, `Alone.cs`) and native commands (`Native.cs` and the files it names) |
| `desktop/` | what the whole Linux desktop needs on top of `../macos/desktop`, and `hostrun`, the other end of native commands |
| `engine/engine` | the Linux end of the pipe; starts Docker in a network of its own |
| `engine.list` | what is downloaded, with checksums |
| `test/` | what [the workflow](../.github/workflows/windows.yml) runs on a real Windows |

The desktop and the gateway are the same as on the Mac and come from [`../macos`](../macos).

## License

[PolyForm Noncommercial 1.0.0](../LICENSE), as the original: free for personal and other noncommercial use.
