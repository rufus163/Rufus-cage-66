# Claude Cage for Windows

Claude Desktop, Claude Code and Chrome (with the Claude extension) in a sealed desktop on your PC. Everything inside reaches the internet only through your proxy, and sees a made-up computer instead of yours.

A native Windows version of [jidouqie/goldcage](https://github.com/jidouqie/goldcage): no Docker Desktop, no batch files, no browser tab. It has its own window, its own small engine and one command, `goldcage`.

## You need

- Windows 11, or Windows 10 22H2, any edition, with about 15 GB of free disk space
- A VPN or proxy app that offers a **local port** (SOCKS5 or HTTP). VLESS, VMess, Trojan and Shadowsocks apps have one, usually under "local port", "SOCKS port", "mixed port" or "inbound". `ssh -N -D 1080 you@your-server` works too. Without one the desktop starts but stays offline, on purpose. The app does not need "allow LAN".

Set your VPN app to its **global** mode. In "rule" or "bypass" mode the app itself sends some sites over your normal connection, and Claude Cage cannot see that.

## Install

Download this repository (**Code > Download ZIP**), unpack it, and connect your VPN. Then double-click **`install.cmd`** in the `windows` folder, or run it in a terminal:

```bat
windows\install.cmd
```

It asks you to confirm your VPN's port. If your PC has no WSL 2 yet, which is Windows' own support for Linux, it asks to install that; Windows then wants your permission and one restart (choose Restart, not Shut down), and setup goes on after it. Everything else it fetches itself, through your VPN, and checks: a small Linux system with Docker, Claude, Claude Code and Chrome. Then it tests the desktop for leaks and puts **Claude Cage** in the Start menu.

Nothing else needs an administrator, except the [native commands](#native-commands-off-until-you-turn-them-on) if you turn them on. Everything is in `%LOCALAPPDATA%\ClaudeCage`. The window and the command are compiled on your PC from the source in [`app`](app), by the C# compiler that is part of Windows. Running a newer version's `install.cmd` upgrades and keeps your files, logins and apps.

## Use

Open **Claude Cage** from the Start menu. Shortcuts such as Ctrl-C, Ctrl-T and Ctrl-W go to the desktop; F11 is full screen. Closing the window stops the video stream; your apps keep running. The Desktop menu has the rest.

Or stay in the terminal (open a new one after installing):

| | |
|---|---|
| `goldcage claude` | Claude Code in your own terminal, running inside the cage |
| `goldcage check` | try to leak, and show what programs can see |
| `goldcage files` | your files, in Explorer |
| `goldcage apps` | the apps you added |
| `goldcage update` | update Claude Desktop, Claude Code, Chrome and the apps you added |
| `goldcage native on` | let Claude run commands on Windows itself |
| `goldcage profile new work` | a second desktop with its own logins, folder, proxy and identity |
| `goldcage backup` / `restore FILE` | logins, settings and your app list, in one file. Desktop, Documents, Downloads and Pictures are not in it: they are on the PC |
| `goldcage help` | everything else |

### Your files

`C:\Users\Public\cage` on the PC is `/workspace` in the desktop. It is the only folder they share, and only your account can open it. The desktop's Desktop, Documents, Downloads and Pictures are inside it, so whatever you save there is in Explorer at once, and the other way round.

It is not in your own user folder because its path can be seen inside, and that would give away your account name. `goldcage config WORKSPACE D:\cage` picks another one.

Projects with thousands of small files (`node_modules`, large git repositories) are much faster in the desktop's own home folder, `~`, than in the shared one. That is so for every Linux on Windows.

### Your apps

Install what you like in the desktop's terminal: `sudo apt update`, then `sudo apt install NAME`, or `sudo apt install ./file.deb` for a downloaded one. 32-bit programs do not run, see below.

An update replaces the Linux system, then brings back your logins and settings, the apps you installed with `apt` or `dpkg`, and files you put anywhere else, such as `/opt` or `/usr/local`. Not kept: `/tmp`, changes to system settings in `/etc`, and databases of server programs in `/var/lib`.

## What is protected

- **Internet address.** The engine has no network card. Its only way out is a pipe to `goldcage.exe`, which connects to your proxy and to nothing else. If the proxy stops, or `goldcage.exe` does, so does the traffic. Inside, a separate gateway container adds a firewall of its own that goes up before the desktop starts. DNS goes through the proxy too, IPv6 is off, and Chrome's WebRTC cannot reveal another address.
- **Your PC.** Programs see a random machine ID, a neutral host name, US English and Los Angeles time. No serial numbers, Wi-Fi names, network addresses, account name or files.
- **Your drives.** An ordinary Linux in WSL can open `C:` and start Windows programs. This one is set up without either, and programs in the desktop cannot use the Hyper-V sockets that lead to them. Blocking those for certain is why 32-bit programs do not run.
- **Your network.** The desktop cannot reach your router, other devices, or anything running on the PC.
- **The window.** It has a random password and listens only on this PC. The page in it cannot contact any other address, and it receives your clipboard only when you press Ctrl-V.

Some things still show: that it is Linux in a container on WSL, and so on a Windows PC; the processor's model, the number of cores and amount of memory; and whatever you type or sign in to. Your account, payment details and habits are yours to manage. To match the time zone and language to your proxy's location: `goldcage config CAGE_TZ Europe/Berlin`, `goldcage config CAGE_LANG de_DE.UTF-8`.

All Linux systems in WSL share one virtual machine. If you use others, someone who controls one of those could look into this one.

Three things do not go through your proxy: Windows' own download of WSL, the question to ipinfo.io in `goldcage check` that finds your PC's own address to compare with, and, if you turn native commands on, Windows' own download from Microsoft of the certificates of well-known authorities it did not have yet.

## Speed

Programs run on the real processor and can use every core. WSL may use up to half of the PC's memory and gives it back when you stop the desktop; `goldcage tune` raises that. There is no graphics card inside, so web pages with heavy 3D are slow, and picture encoding uses the CPU while things move and next to nothing when they don't.

### Native commands (off until you turn them on)

The desktop already uses the real processor, so for speed you do not need these. They are for work that needs Windows itself: .NET, MSBuild, `.exe` files. `goldcage native on` lets Claude run commands there with `hostrun`, in a sandbox that allows the shared folder and your proxy, nothing else. Before switching it on, Claude Cage tries to break out of that sandbox, and leaves it off if anything gets through.

- The sandbox is Windows' own AppContainer in its strictest form, which starts out with no access at all. What ordinary tools need is opened for it from [a short list](app/Doors.cs), so the PC's serial numbers and name, Windows' machine and product IDs, network addresses and account names stay hidden. Windows asks for your permission for that, once.
- For this, `goldcage native on` adds the folder `C:\Program Files\Claude Cage` and a task called Claude Cage to Windows' Task Scheduler, which sets the sandbox up again after a restart. `goldcage native off` removes both and takes the permissions back.
- Those commands can see the Windows version, the programs installed for everyone, the processor and the time zone. They have a network of their own with nothing in it, so they reach neither your home network nor servers running on this PC, and cannot see your network cards. Windows' own DNS and DHCP services, which would ask your home network on a program's behalf, are closed to them as well.
- **Two numbers stay readable, and Windows has no way to hide them:** the drive's volume number and your account's number (its SID, which contains one for this installation of Windows). A program that looks for them can recognise this PC by them until Windows is installed anew. If that matters more than native commands, leave them off; nothing in the desktop can see either.
- They see the shared folder as drive `W:`.
- Names are not looked up in there; the proxy does that. Even `localhost` is a name to Windows, and it looks it up only for programs that may also read the PC's name and your provider's. Node, Python, Java and curl know it by themselves; with other programs write `127.0.0.1`.
- They can use programs that are installed for all users. Claude cannot install any for all users; it can put its own in the shared folder.
- Git Bash and other MSYS or Cygwin programs do not start in there. Shell scripts are better run in the desktop anyway.
- `goldcage native gpu on` opens what the graphics card's drivers need. NVIDIA cards tell their own ID number to any program that asks, so Claude Cage insists on this setting if it finds that to be so.
- HTTPS works in there for programs that bring their own, such as Node, Python, Git, Java and Go. **.NET with NuGet, PowerShell and others leave it to Windows, and need `goldcage native trust on`.** The part of Windows that does it is also the one for signing in, so that makes the sandbox less strict: programs can then learn your account's and this PC's name, and one that sets out to can have Windows look up or contact a server over your normal connection, past the proxy, which would show it your real address. Off, a program can do neither.

## If something is wrong

- **No internet inside:** `goldcage status` says whether the proxy answers. Changed ports? `goldcage config PROXY 7890`.
- **Does not start:** `goldcage logs`. If the engine itself will not start, its log is `%LOCALAPPDATA%\ClaudeCage\engine.log`.
- **"Windows has to restart":** choose Restart. Shut down often only hibernates Windows, which is not enough. Then turn on your VPN and run `goldcage setup`, if it has not started by itself.
- **"Not allowed to run virtual machines":** turn on virtualization (Intel VT-x, or AMD-V / SVM) in the PC's BIOS or UEFI settings.
- **A web app in the desktop needs something on your PC**, such as a local model on port 11434: `goldcage config HOST_PORTS 11434`. That opens only this port.
- **Too big, too small or blurry:** `goldcage config SCALE 1.5`, the same as the display scale in Windows' settings (1, 1.25, 1.5, 1.75 or 2).
- **Smart App Control blocks it:** that Windows 11 feature refuses programs without a paid signature, and these are made on your PC without one.

Remove it with `goldcage uninstall`. It asks before deleting any logins, and leaves your shared folder alone.

## Different from the original's Windows scripts

- No Docker Desktop, and no `sshd` or open firewall port on the PC. The original installs both and gives Claude an unrestricted shell on Windows by default. Here that shell is off, and sandboxed when you turn it on.
- The network is absent rather than redirected, and your proxy app can stay on 127.0.0.1.
- Chrome keeps its own sandbox. The window has a password.
- Not included: wallpapers, and forging the serial numbers of another PC maker. The PC's own never reach the desktop, so there is nothing to forge.

## How it fits together

| | |
|---|---|
| `install.cmd` | compiles `goldcage.exe` and lets it do the rest |
| `app/` | the command (`Goldcage.cs`, `Engine.cs`), the Windows end of the pipe (`Relay.cs`), the window (`Window.cs`) and native commands (`Native.cs` and the files it names) |
| `desktop/hostrun` | their other end, in the desktop |
| `engine/engine` | the Linux end of the pipe; starts Docker in a network of its own |
| `engine.list` | what is downloaded, with checksums |
| `test/` | what [the workflow](../.github/workflows/windows.yml) runs on a real Windows |

The desktop and the gateway are the same as on the Mac and come from [`../macos`](../macos).

## License

[PolyForm Noncommercial 1.0.0](../LICENSE), as the original: free for personal and other noncommercial use.
