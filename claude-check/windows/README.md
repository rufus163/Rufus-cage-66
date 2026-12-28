# Claude Check for Windows

Shows what an ordinary Windows app like Claude can find out on your PC without asking, and what Claude itself may do. Open it before you use Claude. It is the Windows sibling of the Mac app in this folder, and the idea is that of [Loupe](https://github.com/mysk-research/loupe) by Mysk.

For Windows 11, and Windows 10 from version 2004. Nothing to install: it is one small program.

## Start it

Double-click **`build.cmd`**. The C# compiler that is part of Windows turns the source in this folder into `Claude Check.exe`, and opens it. Put that file wherever you like. To remove it, delete the file; it leaves nothing else behind.

If you got the finished `Claude Check.exe` instead, Windows says that it does not know the publisher, because it is not signed: choose **More info > Run anyway**. If Smart App Control is on, Windows does not start unsigned programs at all.

## What it checks

| | |
|---|---|
| **Your Real Address** | what Claude's servers see, and what they see of Claude Code, which skips Windows' proxy; public IPv6; ways around the VPN: a connection tied to your network card, calls (UDP), IPv6, your router (UPnP, NAT-PMP), Teredo |
| **Every Network Address** | each address of each network card, one by one, and what it gives away |
| **VPN & Router** | signs of a VPN, proxy, name servers and DNS leaks, the router's hardware address, networks you have used, Wi-Fi passwords |
| **Claude on This PC** | whether the app and Claude Code are Anthropic's own and not too old, sandbox, open connections past the VPN, somebody reading along, redirected servers, modes that never ask, tools and extensions, keys in their settings, chats on the disk |
| **Keys & Private Files** | your folders, Credential Manager, SSH keys, logins in files, browsers, messages |
| **Name & Accounts** | names and e-mail addresses that any app can read |
| **What You Do Here** | websites looked up, window titles, recent files, notifications, clipboard, USB drives |
| **Camera, Screen & Location** | what Windows lets apps do, whether Claude has used it, administrator rights |
| **Language & Region**, **This PC** | time zone, languages, serial numbers, devices, apps |

**Red** means fix this: it gives your real address away, or Claude is not as it should be. **Orange** might be a risk. **Green** is not one. Where something can be done, the card says what, with a button that opens the right page of Settings or copies a command, and one that undoes it.

If a part could not be looked at, it says so instead of calling it safe. It looks again by itself when your network or VPN changes. **Copy Report** leaves out your addresses, names and serial numbers.

## What it does and does not do

- It changes nothing on your PC and keeps nothing. Private files are only looked at to count things, such as lines with a password in them.
- To find your addresses it asks Claude's servers, Cloudflare, Google, Xiaomi, Akamai, Amazon, ipinfo.io, myip.ipip.net and your router. What it finds is not sent anywhere.
- It shows what an app *can* read. It cannot tell what Claude does read.
- It runs with the rights that Claude has. Do not start it as administrator, or it sees more than Claude does.

## In a terminal

```bat
"Claude Check.exe" --text          the report
"Claude Check.exe" --text --full   with everything in it
"Claude Check.exe" --demo          the window with a made-up PC
"Claude Check.exe" --test          judges made-up PCs
```

`test.ps1` tries it on a real Windows with the real Claude, and changes that PC while doing so; GitHub runs it for every change.

Not made by Anthropic.
