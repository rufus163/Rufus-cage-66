#!/bin/bash
# Puts an older genuine Claude into Applications, in place of the present one. For throwaway Macs only
for sha in $(curl -s -H "Authorization: Bearer ${GH_TOKEN:-}" "https://api.github.com/repos/Homebrew/homebrew-cask/commits?path=Casks/c/claude.rb&per_page=6" | python3 -c 'import json, sys; print(*[c["sha"] for c in json.load(sys.stdin)][3:])'); do
  cask="$(curl -s https://raw.githubusercontent.com/Homebrew/homebrew-cask/$sha/Casks/c/claude.rb)"; ver="$(echo "$cask" | sed -nE 's/^ *version "([^"]+)".*/\1/p' | head -1)"; [ -n "$ver" ] || continue
  curl -sf -o /tmp/old.zip "https://downloads.claude.ai/releases/darwin/universal/${ver%%,*}/Claude-${ver##*,}.zip" && break; done
rm -rf /Applications/Claude.app; ditto -xk /tmp/old.zip /Applications && rm /tmp/old.zip; xattr -dr com.apple.quarantine /Applications/Claude.app
