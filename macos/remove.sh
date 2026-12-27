#!/bin/bash
# Removes everything Claude Cage has put on this Mac, whichever version it was: both apps, the engine with everything in it,
# start-up items, commands, settings and permissions. Shows what there is first, and asks.
#   bash remove.sh        or, without asking:  bash remove.sh -y
# Your own files stay as they are, and so do other apps. The folder it shared with your Mac goes to the Trash, not away.
set -uo pipefail

say()  { printf '%s\n' "$*"; }
step() { printf '\033[1m%s\033[0m\n' "$*"; }
die()  { printf '\033[31m%s\033[0m\n' "$*" >&2; exit 1; }
short() { case "$1" in "$HOME"/*) printf '~%s' "${1#"$HOME"}" ;; *) printf '%s' "$1" ;; esac; }
size() { du -sh "$1" 2>/dev/null | awk '{ print $1; exit }'; }
there() { [ -e "$1" ] || [ -L "$1" ]; }
bundle() { defaults read "$1/Contents/Info" CFBundleIdentifier 2>/dev/null; }
settings() { cat /dev/null "$root"/profiles/*/config "$root"/removed-*/config 2>/dev/null | sed -n "s/^$1=//p" | sort -u; }
within() {  # within SECONDS COMMAND...     macOS has no `timeout`
  local n=$(($1 * 5)) p; shift; "$@" >/dev/null 2>&1 & p=$!
  while kill -0 $p 2>/dev/null; do n=$((n - 1)); [ $n -gt 0 ] || { kill -9 $p 2>/dev/null; return 1; }; sleep 0.2; done; wait $p
}
to_trash() {  # as Finder does it
  osascript -l JavaScript -e 'ObjC.import("Foundation"); function run(a) { return $.NSFileManager.defaultManager.trashItemAtURLResultingItemURLError($.NSURL.fileURLWithPath(a[0]), $(), $()) ? "ok" : "no" }' "$1" 2>/dev/null | grep -q ok && ! there "$1"
}
mine() {  # the programs of its engine and its commands that still run; not this script, nor an editor with one of its files open
  ps -axww -o pid=,uid=,command= | awk -v u="$(id -u)" -v r="$root/" -v me=$$ '$2 == u && $1 != me {
    p = $1; $1 = $2 = ""; sub(/^ +/, ""); n = $0; sub(/ .*/, "", n); sub(/.*\//, "", n); at = index($0, r)
    if (at == 1 || at && n ~ /^(limactl|colima|docker|ssh|sshd|cage-files|cage-sync)$/ || n ~ /^-?bash$/ && index($0, r "src/claudecage")) print p }'
}

main() {
  [ "$(uname -s)" = Darwin ] || [ -n "${CAGE_TEST:-}" ] || die "This is for macOS."
  [ "$(id -u)" != 0 ] || [ -n "${CAGE_TEST:-}" ] || die "Please run this without sudo."
  local yes='' a b f id n p w root apps=() links=() agents=() left=() trash=() stay=() boxes='' nets='' vols='' images='' kept=0 bad=()
  [ "${1:-}" != -y ] || yes=1
  export PATH="$PATH:/opt/homebrew/bin:/usr/local/bin:$HOME/.orbstack/bin:/Applications/OrbStack.app/Contents/MacOS/xbin:/Applications/Docker.app/Contents/Resources/bin:/usr/sbin:/sbin"
  root="${GOLDCAGE_HOME:-$HOME/.goldcage}"; root="${root%/}"; shopt -s nullglob
  case "$root" in ''|"$HOME"|/|/Users|/Users/*/|/Applications|/Library|"$HOME"/Library|"$HOME"/Documents|"$HOME"/Desktop) die "GOLDCAGE_HOME is $root, which cannot be Claude Cage's own folder." ;; /*) ;; *) die "GOLDCAGE_HOME has to be a full path." ;; esac
  if [ -d "$root" ]; then [ -d "$root/profiles" ] || [ -f "$root/src/claudecage" ] || [ -d "$root/engine" ] || [ -n "$(cd "$root" && printf %s src-* engine-*)" ] || [ -z "$(ls -A "$root")" ] || die "$root is there, but does not look like Claude Cage's folder, so nothing was done."; fi
  cd / || exit 1

  # ---------- what is there ----------
  step "Looking for Claude Cage on this Mac..."
  for a in {/Applications,"$HOME/Applications"}/{"Claude Cage Native","Claude Cage","GoldCage"}.app; do
    [ -d "$a" ] || continue; case "$(bundle "$a")" in local.goldcage.app|local.goldcage.native) apps+=("$a") ;; esac
  done
  for f in {/opt/homebrew/bin,/usr/local/bin,"$HOME/.local/bin"}/{claudecage,goldcage}; do [ -L "$f" ] && case "$(readlink "$f")" in "$root"/*) links+=("$f") ;; esac; done
  for f in "$HOME"/Library/LaunchAgents/local.goldcage*.plist; do agents+=("$f"); done
  for id in local.goldcage.app local.goldcage.native; do
    for f in "$HOME/Library"/{"Preferences/$id.plist","Caches/$id","WebKit/$id","HTTPStorages/$id","HTTPStorages/$id.binarycookies","Cookies/$id.binarycookies","Application Support/$id","Saved Application State/$id.savedState"} "$HOME/Library/Preferences/ByHost/$id".*.plist; do ! there "$f" || left+=("$f"); done
  done
  for f in "$HOME"/Library/Logs/DiagnosticReports/{ClaudeCage,GoldCage,cage-files,cage-sync}*.ips "${TMPDIR:-/tmp}"/claudecage-*.command; do left+=("$f"); done
  for id in DARWIN_USER_TEMP_DIR DARWIN_USER_CACHE_DIR; do      # what macOS and its web view keep for the app, and files on their way in
    w="$(getconf $id 2>/dev/null)"; [ -d "$w" ] || continue
    for f in "${w%/}"/{,*+}local.goldcage.{app,native} "${w%/}/TemporaryItems/NSIRD_Claude Cage"*; do ! there "$f" || left+=("$f"); done
  done
  # the folder it shares with the cage: the one it made itself goes, one you chose stays
  while IFS= read -r w; do
    [ -n "$w" ] && [ -d "$w" ] || continue
    case "$w" in /Users/Shared/cage-*/*) n='' ;; /Users/Shared/cage|/Users/Shared/cage-[a-z0-9]*) n=1 ;; *) n='' ;; esac
    case "$n" in 1) trash+=("$w") ;; *) stay+=("$(short "$w"): the folder you chose for sharing files with it") ;; esac
  done <<EOF
$( { settings WORKSPACE; [ ! -O /Users/Shared/cage ] || echo /Users/Shared/cage; } | sort -u)
EOF
  for f in "$HOME"/claudecage-*.tar.gz; do stay+=("$(short "$f"): a backup you made; it has your logins in it"); done
  for f in "$root"/profiles/*/{mac/kept,sync/*/old}; do n="$(ls -A "$f" 2>/dev/null | wc -l)"; kept=$((kept + n)); done
  # in OrbStack, Docker Desktop or Colima, if it ever used one of those; its own engine is all in its folder
  if command -v docker >/dev/null 2>&1 && within 15 docker info; then
    boxes="$(docker ps -a --format '{{.ID}} {{.Names}} {{.Label "com.docker.compose.project"}}' | awk '$2 ~ /^goldcage-files/ || $3 ~ /^goldcage(-[a-z0-9-]+)?$/ { print $1 }')"
    nets="$(docker network ls --format '{{.ID}} {{.Label "com.docker.compose.project"}}' | awk '$2 ~ /^goldcage(-[a-z0-9-]+)?$/ { print $1 }')"
    images="$(docker images --format '{{.Repository}}:{{.Tag}}' | grep -E '^goldcage-(desktop|gateway):')"
    vols="$(docker volume ls -q | grep -xE "desktop_config_[0-9a-f]{6}$(settings DATA_VOLUME | grep -E '^[A-Za-z0-9_.-]+$' | sed 's/\./\\./g; s/^/|/' | tr -d '\n')")"
  elif [ -n "$(settings DATA_VOLUME)" ] && [ ! -x "$root/engine/bin/colima" ]; then
    die "Claude Cage used OrbStack, Docker Desktop or Colima on this Mac, and that is not running. Open it, then run this again, so that what is in there goes too. Nothing was changed."
  fi

  if [ ! -d "$root" ] && [ -z "${apps[*]-}${links[*]-}${agents[*]-}${left[*]-}${trash[*]-}$boxes$nets$vols$images" ]; then say "There is nothing of Claude Cage on this Mac."; return 0; fi
  say; say "This will be deleted for good:"
  for a in ${apps[@]+"${apps[@]}"}; do say "  - $(short "$a")"; done
  [ ! -d "$root" ] || say "  - $(short "$root") ($(size "$root")): the engine, Claude and Chrome in it, and with them your login, chats of Claude Code, bookmarks, and apps you added"
  [ -z "$boxes$nets$vols$images" ] || say "  - its containers, images and data in $(docker info --format '{{.OperatingSystem}}' 2>/dev/null): $(printf '%s ' $vols $images)"
  [ "$kept" = 0 ] || say "  - the older versions of your files, kept for undo ($kept). Need one? Say no now, and get it back in the app first, under My Mac > What Claude Changed"
  n=$((${#links[@]} + ${#agents[@]} + ${#left[@]})); [ $n = 0 ] || say "  - its Terminal command, start-up items, settings and the permissions you gave it"
  for w in ${trash[@]+"${trash[@]}"}; do
    [ "$w" != "${trash[0]}" ] || { say; say "This goes to the Trash, so you can still get things out of it:"; }
    say "  - $w ($(size "$w"), $(find "$w" -type f ! -name .DS_Store 2>/dev/null | wc -l | tr -d ' ') files): the folder it shared with your Mac, with what was saved in the cage's own Desktop, Documents and Downloads"
  done
  say; say "This stays:"; say "  - your own files, as they are now, also where Claude worked in them"
  for f in ${stay[@]+"${stay[@]}"}; do say "  - $f"; done
  say
  if [ -z "$yes" ]; then
    [ -t 0 ] || [ -n "${CAGE_TEST:-}" ] || die "Run this in Terminal, so that it can ask you. Nothing was changed."
    printf 'If Claude is still at work, let it finish first. Delete all of this? Type yes: '; read -r a || a=''
    case "$a" in yes|Yes|YES|y|Y) ;; *) say "Nothing was changed."; return 1 ;; esac
  fi

  # ---------- end it ----------
  say; step "Stopping it..."
  for a in ClaudeCageNative ClaudeCage GoldCage; do pkill -u "$(id -u)" -x "$a"; done 2>/dev/null
  for f in ${agents[@]+"${agents[@]}"}; do b="${f##*/}"; launchctl bootout "gui/$(id -u)/${b%.plist}" 2>/dev/null; done
  if [ -x "$root/engine/bin/colima" ]; then ( unset DOCKER_HOST DOCKER_CONTEXT LIMA_HOME; export PATH="$root/engine/bin:$PATH" DOCKER_CONFIG="$root/engine/docker" COLIMA_HOME="$root/vm" COLIMA_CACHE_HOME="$root/cache"; within 40 "$root/engine/bin/colima" stop --force ); fi
  for n in 1 2 3 4 5 6 7 8 9 10; do p="$(mine)"; [ -n "$p" ] || break; if [ $n -lt 6 ]; then kill $p; else kill -9 $p; fi 2>/dev/null; sleep 0.4; done
  [ -z "$(mine)" ] || die "Some of its programs do not end. Restart your Mac, then run this again. Nothing was deleted."

  # ---------- delete it ----------
  step "Deleting it..."
  [ -z "$boxes" ]  || docker rm -f $boxes >/dev/null 2>&1
  [ -z "$nets" ]   || docker network rm $nets >/dev/null 2>&1
  [ -z "$vols" ]   || docker volume rm $vols >/dev/null 2>&1 || bad+=("the data in your container engine: $(printf '%s ' $vols)")
  [ -z "$images" ] || docker image rm $images >/dev/null 2>&1 || bad+=("the images in your container engine: $(printf '%s ' $images)")
  for id in local.goldcage.app local.goldcage.native; do tccutil reset All "$id"; defaults delete "$id"; done >/dev/null 2>&1      # what you allowed it; while macOS still knows the app
  for f in ${links[@]+"${links[@]}"} ${agents[@]+"${agents[@]}"}; do unlink "$f"; done
  for f in ${left[@]+"${left[@]}"}; do rm -rf "${f:?}"; done
  [ ! -d "$root" ] || { rm -rf "${root:?}" 2>/dev/null || { sleep 1; rm -rf "${root:?}"; }; }
  for a in ${apps[@]+"${apps[@]}"}; do rm -rf "${a:?}" 2>/dev/null; ! there "$a" || to_trash "$a"; done
  for w in ${trash[@]+"${trash[@]}"}; do
    if [ -z "$(find "$w" -type f ! -name .DS_Store 2>/dev/null | head -1)" ]; then rm -rf "${w:?}"; else to_trash "$w"; fi
  done

  for f in ${apps[@]+"${apps[@]}"} ${links[@]+"${links[@]}"} ${agents[@]+"${agents[@]}"} ${left[@]+"${left[@]}"} ${trash[@]+"${trash[@]}"} "$root"; do ! there "$f" || bad+=("$f"); done
  if [ ${#bad[@]} -gt 0 ]; then say; say "Almost everything is gone. macOS did not let this go; drag it to the Trash in Finder:"; for f in "${bad[@]}"; do say "  - $f"; done; return 1; fi
  say; step "Claude Cage is gone from this Mac."
  say "If its icon is still in your Dock, drag it out.$([ -z "${trash[*]-}" ] || printf ' The shared folder is in the Trash; look there before you empty it.')"
}
main "$@"; exit $?
