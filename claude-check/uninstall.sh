#!/bin/zsh
# Removes Claude Check and all it leaves behind, wherever an older version was put. Claude itself is not touched.
pkill -x ClaudeCheck
[ -d "/Volumes/Claude Check" ] && hdiutil detach -quiet "/Volumes/Claude Check"
rm -rf "/Applications/Claude Check.app" "$HOME/Applications/Claude Check.app" "$HOME/Library/Caches/local.claudecheck" "$HOME/Library/HTTPStorages/local.claudecheck" "$HOME/Library/Preferences/local.claudecheck.plist" "$HOME/Library/Saved Application State/local.claudecheck.savedState"
echo "Claude Check is removed."
