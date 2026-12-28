# Claude Guard shows Claude the time zone America/Los_Angeles. The programs that come with Git know it only by its old name, and would take the time of Greenwich
case "$TZ" in America/Los_Angeles) export TZ=PST8PDT ;; esac
# a file of your own for this still gets its turn
if [ -n "$CLAUDE_GUARD_BASH_ENV" ] && [ -f "$CLAUDE_GUARD_BASH_ENV" ]; then . "$CLAUDE_GUARD_BASH_ENV"; fi
