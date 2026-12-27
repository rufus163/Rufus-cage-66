# Claude Cage

Claude Desktop, Claude Code and Chrome in a sealed desktop on your own computer. Everything inside reaches the internet only through your VPN or proxy, and sees a made-up computer instead of yours. Nothing goes online before every safety check has passed.

| | |
|---|---|
| **[macOS](macos/)** | ready: Claude in an ordinary Mac window, working in your own files. See [macos/README.md](macos/README.md) |
| **Windows** | planned, will be in `windows/` |

To install on a Mac: **Code > Download ZIP**, unpack it, connect your VPN, and run this in Terminal:

```sh
cd ~/Downloads/ClaudeCage-main/macos && bash install.sh
```

The same command updates an existing installation and keeps your files, logins and apps. To remove everything of it: `bash remove.sh`.

Based on [jidouqie/goldcage](https://github.com/jidouqie/goldcage). License: [PolyForm Noncommercial 1.0.0](LICENSE), free for personal and other noncommercial use.
