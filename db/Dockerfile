# Migration image for Kubernetes: the db/init scripts plus a runner.
# Based on the same mysql image as the database, so the node already has its layers.
FROM mysql:8.4
COPY init/ /migrations/
COPY migrate.sh /usr/local/bin/migrate.sh
ENTRYPOINT ["/usr/local/bin/migrate.sh"]
