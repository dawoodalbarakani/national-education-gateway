FROM postgres:17-alpine

RUN apk add --no-cache bash coreutils jq restic ca-certificates openssh-client \
    && mkdir -p /var/lib/neg-backup \
    && chown postgres:postgres /var/lib/neg-backup

COPY --chown=postgres:postgres scripts/ /usr/local/bin/neg-backup/
RUN chmod 0555 /usr/local/bin/neg-backup/*.sh /usr/local/bin/neg-backup/common.sh

USER postgres
WORKDIR /var/lib/neg-backup
ENV HOME=/var/lib/postgresql

ENTRYPOINT ["/usr/local/bin/neg-backup/backup.sh"]
