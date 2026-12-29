#!/bin/bash
# Allows the notifications of Claude Guard on a test Mac, in System Settings, on the page that Claude Guard itself opens. For throwaway Macs only
G="/Applications/Claude Guard.app/Contents/MacOS/ClaudeGuard"; shot() { screencapture -x /tmp/s.png; sips -Z 1300 -s format jpeg -s formatOptions 60 /tmp/s.png --out /tmp/s.jpg >/dev/null; echo "PICTURE $1 $(base64 -i /tmp/s.jpg | tr -d '\n')"; }
open "x-apple.systempreferences:com.apple.Notifications-Settings.extension?id=local.claudeguard"; sleep 6
/tmp/click 0.8015 0.165; sleep 2; shot settings
osascript -e 'quit app "System Settings"' > /dev/null 2>&1
