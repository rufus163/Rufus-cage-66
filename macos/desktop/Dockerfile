# The cage: Debian with Claude Desktop, Claude Code and Chrome, streamed by Selkies.
# Everything downloaded here goes through your proxy (compose.yaml passes it in).
ARG BASE_IMAGE=ghcr.io/linuxserver/baseimage-selkies:debiantrixie@sha256:8a46d5b8a7df3424f93f7a9296722d7ba02eb1e79e01a8b3a54fb05c829d2180

# Only the package sources that are needed, and over HTTPS, so the proxy sees nothing but the server's name
FROM ${BASE_IMAGE} AS base
RUN rm -f /etc/apt/sources.list.d/*; \
    { echo 'deb https://deb.debian.org/debian trixie main'; \
      echo 'deb https://deb.debian.org/debian trixie-updates main'; \
      echo 'deb https://deb.debian.org/debian-security trixie-security main'; } > /etc/apt/sources.list; \
    printf 'Acquire::Retries "5";\n' > /etc/apt/apt.conf.d/80retries

# --- keysync: keeps typed accents, smart quotes and emoji from being lost (see keysync/im-keysync.c)
# --- mac-files: this end of the pipe to your files (see macfiles/mac-files.c)
FROM base AS tools
RUN apt-get update \
 && DEBIAN_FRONTEND=noninteractive apt-get install -y --no-install-recommends \
      gcc libc6-dev pkg-config libgtk-3-dev
COPY keysync/im-keysync.c macfiles/mac-files.c /src/
RUN gcc -shared -fPIC -O2 -Wall -Werror -o /src/im-keysync.so /src/im-keysync.c $(pkg-config --cflags --libs gtk+-3.0 x11) \
 && gcc -static -pthread -O2 -Wall -Werror -Wno-misleading-indentation -o /src/mac-files /src/mac-files.c

FROM base
LABEL org.opencontainers.image.title="Claude Cage for macOS" \
      org.opencontainers.image.description="Personal macOS version of GoldCage by jidouqie" \
      org.opencontainers.image.source="https://github.com/jidouqie/goldcage" \
      org.opencontainers.image.licenses="PolyForm-Noncommercial-1.0.0"

ARG CLAUDE_SIGNER=31DDDE24DDFAB679F42D7BD2BAA929FF1A7ECACE

RUN set -eux; \
    apt-get update; \
    DEBIAN_FRONTEND=noninteractive apt-get install -y --no-install-recommends \
      ca-certificates curl gnupg sudo locales tzdata procps jq git ripgrep openssh-client \
      gnome-keyring libsecret-1-0 libsecret-tools xfce4-terminal socat x11-xserver-utils sox libsox-fmt-pulse \
      fonts-noto-cjk fonts-noto-color-emoji libgtk-3-0t64 libgtk-3-bin; \
    curl -fsSL --retry 3 -o /usr/share/keyrings/claude-desktop.asc https://downloads.claude.ai/claude-desktop/key.asc; \
    gpg --show-keys --with-colons /usr/share/keyrings/claude-desktop.asc | grep -q "fpr:::::::::${CLAUDE_SIGNER}:"; \
    echo "deb [arch=amd64,arm64 signed-by=/usr/share/keyrings/claude-desktop.asc] https://downloads.claude.ai/claude-desktop/apt/stable stable main" \
      > /etc/apt/sources.list.d/claude-desktop.list; \
    curl -fsSL --retry 3 https://dl.google.com/linux/linux_signing_key.pub | gpg --dearmor -o /usr/share/keyrings/google-chrome.gpg; \
    echo "deb [arch=amd64,arm64 signed-by=/usr/share/keyrings/google-chrome.gpg] https://dl.google.com/linux/chrome/deb/ stable main" \
      > /etc/apt/sources.list.d/google-chrome.list; \
    apt-get update; \
    DEBIAN_FRONTEND=noninteractive apt-get install -y --no-install-recommends claude-desktop; \
    DEBIAN_FRONTEND=noninteractive apt-get install -y --no-install-recommends google-chrome-stable \
      || DEBIAN_FRONTEND=noninteractive apt-get install -y --no-install-recommends chromium; \
    apt-get clean; rm -rf /var/lib/apt/lists/*

COPY --from=tools /src/im-keysync.so /tmp/
COPY root/ /
COPY --from=tools /src/mac-files /usr/local/lib/cage/
RUN bash /usr/local/lib/cage/finish-image

# ---- Picture ----
# 4:2:0 video while things move, exact pixels once they stop: about a third less CPU than always-4:4:4, same sharp text.
# The picture only travels inside this Mac, so no data limit (the default starts at 4 Mbit/s) and fine quality: with less,
# fading or scrolling dark windows keep blocks in the wrong shade.
ENV SELKIES_WM=true SELKIES_DESKTOP="false|locked" SELKIES_SESSION_SWITCH=false SELKIES_WM_MENUS=false SELKIES_WM_KEYBINDS=false \
    SELKIES_ENCODER=h264enc SELKIES_VIDEO_FULLCOLOR=false SELKIES_VIDEO_LOSSLESS_STILL=true \
    SELKIES_VIDEO_CRF=12,5-50 SELKIES_VIDEO_PAINTOVER_CRF=12,5-50 SELKIES_CONGESTION_CONTROL=false \
    SELKIES_CPU_ENCODE_THREADING=true SELKIES_FRAMERATE=60,8-120 \
    SELKIES_USE_BROWSER_CURSORS=true SELKIES_USE_CSS_SCALING=false \
    SELKIES_MAC_CMD_AS_CTRL=true GTK_IM_MODULE=keysync \
# ---- Things nobody asked for, and doors nobody needs open ----
    SELKIES_ALLOWED_ORIGINS= SELKIES_COMMAND_ENABLED=false SELKIES_ENABLE_SHARING=false \
    SELKIES_ENABLE_METRICS_HTTP=false SELKIES_SECOND_SCREEN=false SELKIES_PRINTING_ENABLED=false \
    SELKIES_FILE_DIALOGS=false SELKIES_FILE_TRANSFERS=none SELKIES_UI_SIDEBAR_SHOW_APPS=false SELKIES_UI_SHOW_LOGO=false \
    SELKIES_UI_SIDEBAR_SHOW_SHARING=false SELKIES_UI_SIDEBAR_SHOW_GAMING_MODE=false \
    SELKIES_UI_SIDEBAR_SHOW_SOFT_BUTTONS=false SELKIES_UI_SIDEBAR_SHOW_WEBCAM=false \
    SELKIES_APP_LOGS=false NO_GAMEPAD=1 NO_WEBCAM=1 NO_STEAM=true START_DOCKER=false
