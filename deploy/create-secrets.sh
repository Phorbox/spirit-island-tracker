#!/usr/bin/env bash
# Creates the secrets the deployment needs. Run once against the cluster, from a machine
# with kubectl access. Secrets are never committed to git.
#
#   CLOUDFLARE_TUNNEL_TOKEN=...   token from Cloudflare Zero Trust > Networks > Tunnels
#   GHCR_USER / GHCR_TOKEN        optional: only if the GHCR images are private
#                                 (a GitHub token with read:packages)
#
# Writes the generated write key to stdout once; keep it to add or delete games.
set -euo pipefail

ns=spirit-tracker
rand() { openssl rand -base64 24 | tr -d '/+=' ; }

kubectl get namespace "$ns" >/dev/null 2>&1 || kubectl create namespace "$ns"

if ! kubectl -n "$ns" get secret spirit-tracker-db >/dev/null 2>&1; then
  kubectl -n "$ns" create secret generic spirit-tracker-db \
    --from-literal=root-password="$(rand)" \
    --from-literal=tracker-password="$(rand)" \
    --from-literal=stats-password="$(rand)"
  echo "Created spirit-tracker-db"
else
  echo "spirit-tracker-db already exists; leaving it (changing it would lock the apps out of MySQL)"
fi

if ! kubectl -n "$ns" get secret spirit-tracker-app >/dev/null 2>&1; then
  key="$(rand)"
  kubectl -n "$ns" create secret generic spirit-tracker-app --from-literal=write-key="$key"
  echo "Created spirit-tracker-app. Your write key (save it): $key"
fi

if [[ -n "${CLOUDFLARE_TUNNEL_TOKEN:-}" ]]; then
  kubectl -n "$ns" create secret generic cloudflared --from-literal=token="$CLOUDFLARE_TUNNEL_TOKEN" \
    --dry-run=client -o yaml | kubectl apply -f -
  echo "Created/updated cloudflared"
else
  echo "CLOUDFLARE_TUNNEL_TOKEN not set; skipping cloudflared (the tunnel pod will wait for it)"
fi

if [[ -n "${GHCR_TOKEN:-}" ]]; then
  kubectl -n "$ns" create secret docker-registry ghcr-pull --docker-server=ghcr.io \
    --docker-username="${GHCR_USER:?set GHCR_USER}" --docker-password="$GHCR_TOKEN" \
    --dry-run=client -o yaml | kubectl apply -f -
  echo "Created/updated ghcr-pull"
fi
