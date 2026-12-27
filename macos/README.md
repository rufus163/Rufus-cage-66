# Claude Cage Native for macOS

Claude, Claude Code and a browser in an ordinary Mac window, sealed off from your Mac. Everything in there reaches the internet only through your proxy, sees a made-up computer instead of yours, and stays offline until every safety check has passed. Claude still works in your files where they are, without seeing what they and your Mac say about you. File dialogs, notifications and downloads are the Mac's own.

A macOS version of [jidouqie/goldcage](https://github.com/jidouqie/goldcage). The Terminal command is `claudecage`.

Until version 1.5 there was a second app, a whole Linux desktop in a window. It is [still in the history](https://github.com/rufus163/ClaudeCage/tree/c24eb604437fff732c1792670dee78fe518ed3c8/macos), but no longer part of this.

## You need

- macOS 13 or newer, Apple silicon or Intel, with about 10 GB of free disk space
- A VPN or proxy app that offers a **local port** (SOCKS5 or HTTP). VLESS, VMess, Trojan and Shadowsocks apps have one, usually under "local port", "SOCKS port", "mixed port" or "inbound". `ssh -N -D 1080 you@your-server` works too. Without one it starts but stays offline, on purpose.

Set your VPN app to its **global** mode. In "rule" or "bypass" mode the app itself sends some sites over your normal connection, and Claude Cage cannot stop that. The check notices it, and stays locked.

## Install

Connect your VPN, then:

```sh
bash install.sh
```

It asks you to confirm your VPN's port and, if they are missing, to install Apple's command line tools. Everything else it fetches itself, through your VPN: a small container engine, Claude, Claude Code and Chrome. Then it tests the cage for leaks and puts Claude Cage Native in your Applications folder (the one in your home folder if your account may not change the main one). No sudo. The download can go to the Trash afterwards; leave the hidden folder `~/.goldcage` alone, it holds everything. For a newer version, download its zip and choose **Install Update...** in the app's own menu, or run its `install.sh`. Your files, logins and apps stay. If the older desktop app is there, an update removes that app and keeps the rest.

macOS cannot run containers by itself, which is what the engine is for: a small Linux machine on Apple's own virtualization, kept in `~/.goldcage`. Of your disk it sees the shared folder and nothing else. If you already have OrbStack, Docker Desktop or Colima, Claude Cage uses that instead.

### Remove it, or start over

```sh
bash remove.sh
```

This deletes everything Claude Cage has put on your Mac, of any version: the apps, the engine with Claude and Chrome in it, and with them your login there and the kept versions of your files, its settings, permissions, start-up items and Terminal command. It lists all of it first and asks once. Your own files stay as they are; the folder it shared with your Mac goes to the Trash. `claudecage uninstall` does the same.

To start over, run it and then `bash install.sh`. You sign in to Claude and confirm your VPN again. Not needed for an update: `install.sh` alone does that, and keeps both.

## Use

### First the check

The app opens with a page that checks everything, which takes some seconds. Until all of it has passed, nothing in the cage can go online: not Claude, not Chrome, nothing else. That lock is in the gateway, outside the cage, so no program in there can open it.

From the inside, the check tries to get around your VPN, reach your network, read things about your Mac and break out, and it looks at what Chrome tells websites. Then it asks five websites in different countries where they see you. The first time, you are asked whether that is your VPN; to show you the difference, your Mac then also asks ipinfo.io for its own address. After that:

- **Ready**, with a green shield: everything passed. The page shows where websites see you.
- **Locked**: something did not pass. It is at the top of the list, with what to do. **Check Again** when it is fixed.
- **Paused**: your VPN stopped answering while you were working. The cage is cut off, and goes on by itself when the VPN is back.

If your VPN moves to another country or company, or turns out to be off, it locks and checks again. An open app looks at once when your Mac wakes up or changes networks; otherwise the address is looked at every 25 seconds, and the country Cloudflare puts it in about every 100. So if your VPN app keeps its port open and lets traffic out directly when you switch it off, websites could see your own address for up to that long. A VPN app with a kill switch closes that gap. The cage's clock follows your VPN's location, unless you set it yourself.

The websites asked are ipinfo.io, Cloudflare, Amazon, ipify.org and one in China, myip.ipip.net (and ipwho.is if ipinfo.io does not answer); the one in China finds VPN apps that send some sites around the VPN. They see your VPN's address like any site you visit. No check can see what you type, the accounts you sign in to, or what your VPN company records.

### The window

The sidebar has Claude, Claude Code (which opens in your Mac's Terminal), a browser for signing in and looking things up, and **My Mac**, with what Claude changed. Quitting stops the cage and frees its memory; **Quit and Keep Claude Running** (Option-Cmd-Q) does not.

- **Files.** Claude sees your files where they are and works in them directly. When it asks for a file or folder, the Mac's own dialog opens. You can also copy files in Finder and press Cmd-V, or drop them on the window.
- **Downloads** go straight to your Downloads folder, and macOS checks programs among them before they open, as with ones from the web. **File > Ask Where to Save** asks each time instead. The browser's Save As always asks.
- **Microphone:** off until you choose **Cage > Microphone**, or a program such as Claude's voice input asks and you choose Allow.
- **Browser:** Chrome, with the Claude extension. Everything you sign in to there stays in the cage.

### Your files, and what Claude does not get to see

Your home folder and iCloud Drive are in the cage as `/home/me`. There is no copy and nothing to connect. A small program on your Mac stands in between: whenever something in the cage wants to look at, read or change a file, that program answers, and it leaves out what would say who you are:

- **What macOS and your apps keep about you is not there at all:** the Library folder (with your Apple account, mail, messages and browser data), settings in names that start with a dot in your home folder, applications, photo and music libraries. Nor is your account name, the size of your disk, or the labels macOS puts on files.
- **Passwords and keys are locked.** Claude sees that a `.env` file, a private key or a password database is there, but not what is in it. The same goes for text with a known kind of key in it, or with this Mac's serial number. The window tells you when Claude wanted one of them, and **My Mac > Kept From Claude** lets you share it.
- **Git's own folder is locked** in projects you already have, as it holds your name, your e-mail address and the project's whole past. Share it there if Claude is to look at the history or commit.
- **Photos do not say where they were taken.** Videos are not changed, and may.
- **Nothing that runs by itself gets in.** If Claude changes a file that your Mac or editor would run unasked, such as `.vscode/tasks.json` or a Git hook, it works with its own version until you choose **Use Claude's Version**.
- **Everything can be undone.** **My Mac > What Claude Changed** lists what it changed, created, moved or deleted. The versions from before are kept for 30 days, up to 20 GB, and those of the last three days in any case.

What this cannot do: Claude reads what is in your other files, and what it reads goes to Anthropic, as with any use of Claude. If a document has your name or address in it, Claude can read that. The check for keys knows many kinds, not all. If you would rather decide folder by folder, switch **File > Claude Works in All My Files** off. **Open Folder...** then connects one at a time, with a copy for Claude that a program on your Mac keeps in step with yours.

macOS asks once whether the app may use Desktop, Documents, Downloads and iCloud Drive, and again after an update. If you say no to one, Claude does not see that folder; System Settings > Privacy & Security > Files & Folders has the switches. Other disks and the folders of Dropbox, Google Drive or OneDrive are not in the cage; a file from there goes in as a copy when you choose it.

Folders that belong to one system, such as `node_modules`, are separate: Claude has its own, so run `npm install` on both. Programs in the cage that watch a folder notice their own changes, not the ones you make on the Mac.

### In Terminal

| | |
|---|---|
| `claudecage claude` | Claude Code in your own Terminal, running inside the cage, in the folder you are in |
| `claudecage check` | every check, and the lock |
| `claudecage vpn` | the VPN you confirmed. `vpn forget "AS20473 US"` takes one back |
| `claudecage mac off` | Claude sees only the shared folder and folders you connect with `sync add FOLDER`; `mac on` is the default |
| `claudecage files` | the shared folder, in Finder |
| `claudecage shell` | a shell in the cage, for installing apps |
| `claudecage apps` | the apps you added |
| `claudecage update` | update Claude Desktop, Claude Code, Chrome and the apps you added |
| `claudecage native on` | let Claude use the Mac itself for heavy work |
| `claudecage profile new work` | a second cage with its own logins, folder, proxy and identity |
| `claudecage backup` / `restore FILE` | logins, settings and your app list, in one file. Desktop, Documents, Downloads and Pictures are not in it: they are on the Mac |
| `claudecage help` | everything else |

### The shared folder

`/Users/Shared/cage` on the Mac is `/workspace` in the cage. It always works, also while the app is closed, and folders connected one by one are copies in `Projects` there. While the app is open, or Claude Code runs in your Terminal, Desktop, Documents, Downloads and Pictures in the cage are your own; otherwise they are those in the shared folder. In the app: **File > Show Shared Folder in Finder**.

If you had files in those four folders before they were shared, they were copied over and compared; the originals are in `.before-sharing` in the cage's home folder, for you to delete.

### Your apps

Programs and tools that Claude needs in the cage go in with `claudecage shell`: `sudo apt update`, then `sudo apt install NAME`, or `sudo apt install ./file.deb` for a downloaded one. On an Apple silicon Mac they have to be for Linux on ARM64.

### What an update keeps

An update replaces the Linux system, then brings back what is yours:

- **Logins** and settings of Claude, Claude Code, Chrome and your own apps, as well as everything in the home folder.
- **Apps** installed with `apt` or `dpkg`, with the package sources you added. They are downloaded again in the background after the first start. `claudecage apps` lists them, and `claudecage apps forget NAME` drops one that no longer exists.
- **Files** anywhere else, such as `/opt`, `/usr/local` or a folder of your own like `/data`.

Not kept: `/tmp`, changes to system settings in `/etc`, and databases of server programs in `/var/lib`.

## What is protected

- **Internet address.** A separate gateway container holds the only network connection. Its firewall goes up before the cage starts, is locked until every check has passed, and even then allows one destination: your proxy. The permission runs out by itself every 100 seconds and is renewed only while websites still see your VPN. If the tunnel or proxy fails, traffic stops. DNS goes through the proxy too, IPv6 is off, and Chrome's WebRTC cannot reveal another address.
- **Your Mac.** Programs see a random machine ID, a neutral host name, US English and Los Angeles time. No serial numbers, Wi-Fi names, network addresses or account name.
- **Your files.** The cage never gets your disk. It gets answers from a program on your Mac, which leaves out what macOS and your apps keep about you, passwords and keys, and follows no link out of your home folder. The cage's end of that pipe is a container of its own that starts with full rights in the engine, puts the folder in place, gives the rights up, and has no network.
- **Your network.** The cage cannot reach your router, other devices, or anything running on the Mac.
- **The window.** It has a random password and listens only on this Mac. The page in it cannot contact any other address, and it receives your clipboard only when you press Cmd-V. Files go through a macOS dialog that you answer, and macOS checks downloaded programs before they open, as with ones from the web.

Some things still show: that it is Linux in a container, the number of cores and amount of memory, on Apple silicon that the processor is Apple's, and whatever you type or sign in to. With Claude Cage's own engine or Colima, files also carry your Mac's user number, usually 501, which hints at a Mac but is the same on most of them. Your account, payment details and habits are yours to manage. The time zone follows your VPN. For the language of your VPN's country: `claudecage config CAGE_LANG de_DE.UTF-8`.

With Claude Cage's own engine, every download goes through your proxy, and the engine has a second firewall of its own: from the first moment of its start it can reach your Mac, where the proxy is, and nothing else. (That second one is left out if you use a proxy on another machine by its name rather than its number.) OrbStack, Docker Desktop and Colima fetch the base images over the Mac's normal connection; the software installed on top still comes through your proxy.

## Speed

Scrolling follows your fingers directly, and the picture keeps pace with your screen, up to 120 times a second. Programs run on the real processor (Apple silicon stays arm64), can use every core, and get memory when they need it. What Claude builds and calculates steps back for the picture, so typing and scrolling stay smooth meanwhile. The built-in engine may use up to half of the Mac's memory, and gives it back when you quit; `claudecage tune` raises that to three quarters. There is no graphics card in the cage; the processor draws 3D pages, such as Claude's 3D builds, so simple models are usable and very detailed ones are slow. And picture encoding uses the CPU while things move and next to nothing when they don't.

### Native commands (off until you turn them on)

`claudecage native on` lets Claude run builds, tests and scripts directly on macOS, with no virtual machine in between. They run in a macOS sandbox that allows the shared folder and your proxy, nothing else. Before switching it on, Claude Cage tries to break out of that sandbox, and leaves it off if anything gets through.

- Those commands can see the Mac's name, your account name and full name, and the macOS version. If that matters more than speed, leave it off.
- Install tools such as Homebrew packages yourself, from Terminal. Claude can use them but not add them.
- `/tmp` is closed; programs use `$TMPDIR`.
- `claudecage native gpu on` adds the GPU and media engine.
- `claudecage native trust on` helps if Go or Swift programs fail with certificate errors.

## If something is wrong

- **A website thinks you are a robot** ("Verify you are human" fails, or Cloudflare's Turnstile says 600010): Chrome in the cage is an ordinary Chrome; the one thing that differs from most computers is that 3D is drawn by the processor, and websites can see that. The other usual reason is the VPN's address, which many people share. Try another server, or one your VPN calls residential or dedicated. Stay signed in and keep the cookies; both help. While Claude steers the browser, such checks are meant to fail: do that step yourself.
- **"Locked" although the VPN is on:** the top line of the list says what did not pass. With an app that has "rule" and "global" modes, choose global. You said No to your own VPN by mistake? **But That Is My VPN** puts it right.
- **No internet inside:** `claudecage status` says whether the proxy answers. Changed ports? `claudecage config PROXY 7890`.
- **Does not start:** `claudecage logs`. If the engine itself will not start, its log is `~/.goldcage/engine.log`.
- **A web app in the cage needs something on your Mac**, such as a local model on port 11434: `claudecage config HOST_PORTS 11434`. That opens only this port.
- **An app looks or behaves oddly:** `claudecage config SMOOTH off` goes back to Linux's older display system, with less fluid scrolling. `on` returns.
- **Blurry or too big on an ordinary monitor:** `claudecage config SCALE 1`.

## Different from the original

- The firewall is in place from the first moment and through crashes and restarts, and Docker's own DNS can no longer go around the proxy.
- The original's bridge gave Claude an unrestricted shell on the Mac and was on by default. Here it is sandboxed and off by default.
- Chrome keeps its own sandbox. The window has a password.
- Nothing goes online before the checks have passed.
- An app of its own instead of a Linux desktop in a browser tab, and the layer that lets Claude work in your own files.
- Not included: wallpapers, and the option that forges the serial numbers of another PC maker. There is no need to forge any: the Mac's own serial numbers never reach the cage, and the made-up ones of the engine's Linux are hidden.

## License

[PolyForm Noncommercial 1.0.0](LICENSE), as the original: free for personal and other noncommercial use. The input method bridge `desktop/keysync/im-keysync.c` is the original author's. `desktop/seccomp.json` is based on the default profile of Moby, and `native/cage.sb` borrows from Anthropic's sandbox-runtime, both Apache 2.0.
