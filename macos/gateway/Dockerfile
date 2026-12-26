# The only way out of the cage. Pinned, so an upstream release can't change behaviour underneath you.
ARG SINGBOX_IMAGE=ghcr.io/sagernet/sing-box:v1.14.11
FROM ${SINGBOX_IMAGE}
COPY start.sh /gateway.sh
RUN chmod 755 /gateway.sh
ENTRYPOINT ["/gateway.sh"]
