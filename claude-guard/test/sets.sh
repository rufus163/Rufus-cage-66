#!/bin/bash
# Each protection switched off: only what belongs to it may be open then. First on a Mac that leaks, then on one that does not.
# Without "vpn" both give the address away, as this Mac has no real tunnel that other connections would go through
cd "$(dirname "$0")/../.."; bad=0; no() { echo "FAIL  $*"; bad=1; }; yes() { echo "ok    $*"; }; G="/Applications/Claude Guard.app/Contents/MacOS/ClaudeGuard"; A=" vpn address freeze zone region language location apps chrome docker "
try() {  # try NAME VERDICT PROTECTION...: these are on
  local n="$1" v="$2"; shift 2; bash /tmp/confirm; "$G" --drive --set="$(echo "$@" | tr ' ' ',')" > /tmp/t 2>&1; echo "--- $n"; grep -vE ' 0 tried|open: none$' /tmp/t
  grep -E '(: on,|always closed:)' /tmp/t | grep -v 'open: none$' | grep -q . && no "$n: something is open that should be closed" || yes "$n: nothing else is open"
  grep -q "verdict: $v" /tmp/t && yes "$n: verdict as it should be" || no "$n: the verdict should be $v"; }
without() { local a="$A" x; for x in "$@"; do a="${a/ $x / }"; done; echo $a; }
try "all on" safe $A; try "without vpn" no $(without vpn); try "without address" no $(without address); try "without freeze" less $(without freeze); try "without zone and region" less $(without zone region); try "without language" less $(without language); try "without location" less $(without location); try "all there is" safe $A cowork private keys serial
grep -qE 'keys: on, [0-9]+ tried, open: none' /tmp/t && yes "keys and logins are closed" || no "keys and logins are open"; grep -qE 'cowork: on, [0-9]+ tried, open: none' /tmp/t && yes "Cowork is closed" || no "Cowork is open"
bash claude-guard/test/leaky.sh tight; try "tight, without vpn" no $(without vpn); try "tight, without the last three" safe $(without apps chrome docker); exit $bad
