#!/bin/bash
# Allows the notifications of Claude Guard on a test Mac, as a click on Allow would. For throwaway Macs only
P=~/Library/Preferences/com.apple.ncprefs.plist; G="/Applications/Claude Guard.app/Contents/MacOS/ClaudeGuard"
python3 - "$P" <<'S'
import plistlib, sys
d = plistlib.load(open(sys.argv[1], 'rb')); print('known apps:', len(d.get('apps', [])))
for a in d.get('apps', []):
    if a.get('bundle-id') == 'local.claudeguard': print('ours:', {k: v for k, v in a.items() if not isinstance(v, bytes)})
S
exit 0
