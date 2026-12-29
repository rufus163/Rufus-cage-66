#!/bin/bash
# Allows the notifications of Claude Guard on a test Mac, in System Settings, on the page that Claude Guard itself opens. For throwaway Macs only
cat > /tmp/allow.scpt <<'S'
on run
  set found to ""
  tell application "System Events" to tell process "System Settings"
    set frontmost to true
    repeat with e in (entire contents of window 1)
      try
        if class of e is checkbox then
          set t to ""
          try
            set t to (name of e) as text
          end try
          try
            set t to t & "/" & (description of e)
          end try
          set found to found & t & "=" & (value of e as text) & "; "
          if value of e is 0 and found does not contain "clicked" then
            click e
            set found to found & "clicked; "
          end if
        end if
      end try
    end repeat
  end tell
  return found
end run
S
open "x-apple.systempreferences:com.apple.Notifications-Settings.extension?id=local.claudeguard"; sleep 6; osascript /tmp/allow.scpt 2>&1 | cut -c1-900; sleep 2; screencapture -x /tmp/s.png; sips -Z 1300 -s format jpeg -s formatOptions 60 /tmp/s.png --out /tmp/s.jpg >/dev/null; echo "PICTURE settings $(base64 -i /tmp/s.jpg | tr -d '\n')"
osascript -e 'quit app "System Settings"' > /dev/null 2>&1; echo "noted in:"; grep -rl claudeguard ~/Library/Preferences ~/Library/Group\ Containers/group.com.apple.usernoted 2>/dev/null
