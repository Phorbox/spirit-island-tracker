# Deploying to the homelab (k3s + Argo CD + Cloudflare Tunnel)

```mermaid
flowchart LR
    Dev[git push / merge to main] --> CI[GitHub Actions: CI]
    CI -->|tests pass| Deploy[GitHub Actions: Deploy]
    Deploy -->|push images| GHCR[(ghcr.io)]
    Deploy -->|commit new image tags| Repo[(GitHub repo)]
    Argo[Argo CD in k3s] -->|watches| Repo
    Argo -->|applies| K3s[spirit-tracker namespace]
    K3s -->|pulls| GHCR
    Visitor[Visitor] --> CF[Cloudflare] -->|tunnel, outbound only| K3s
```

**How a change ships.** CI runs on every push. When it passes on `main`, the Deploy workflow
builds three images (API, stats service, database migrations), pushes them to GitHub
Container Registry tagged `sha-<commit>`, and commits those tags to
`deploy/overlays/homelab/kustomization.yaml`. Argo CD, running inside the cluster, sees the
commit and syncs: MySQL and Kafka first, then the migration and topic jobs, then the API,
the stats service and the tunnel.

**Why no self-hosted runner.** Argo CD *pulls* from GitHub, so GitHub never needs a way into
the home network and the runners can stay GitHub-hosted. Nothing listens on a public port at
home: the Cloudflare Tunnel is an outbound connection from the cluster.

**Rolling back.** Revert the "Deploy sha-..." commit on `main`. Argo CD rolls back to the
previous images.

## What runs in the cluster

| Workload | Kind | Memory limit |
|---|---|---|
| MySQL 8.4 (2 Gi volume) | StatefulSet | 512 Mi |
| Kafka 4.4, KRaft, one broker (2 Gi volume) | StatefulSet | 640 Mi |
| API (+ web UI) | Deployment | 256 Mi |
| Stats service | Deployment | 256 Mi |
| cloudflared | Deployment | 128 Mi |
| db-migrate, kafka-topics | Jobs on each sync | short-lived |

About 1.8 GB at the limits; around 1 GB in practice. Volumes use the cluster's default
StorageClass (`local-path` on k3s). Argo CD itself adds roughly 0.5-1 GB if it isn't
already installed.

## One-time setup

You need `kubectl` access to the k3s cluster, and a domain on Cloudflare (free plan is fine).

### 1. Install Argo CD (skip if it's already there)

```bash
kubectl create namespace argocd
kubectl apply -n argocd --server-side -f https://raw.githubusercontent.com/argoproj/argo-cd/stable/manifests/install.yaml
```

### 2. Let the cluster read the repo and images (only if the repo is private)

Create a fine-grained GitHub token with read-only **Contents** access to this repo, plus a
classic token with `read:packages` for the images (one classic token with `repo` and
`read:packages` covers both).

```bash
kubectl -n argocd create secret generic repo-spirit-tracker \
  --from-literal=type=git \
  --from-literal=url=https://github.com/Phorbox/spirit-island-tracker.git \
  --from-literal=username=Phorbox \
  --from-literal=password=<token>
kubectl -n argocd label secret repo-spirit-tracker argocd.argoproj.io/secret-type=repository
```

The image pull secret is created in step 4 (`GHCR_USER` / `GHCR_TOKEN`). If you make the
repo and its packages public later, neither is needed.

### 3. Create the Cloudflare Tunnel

1. Cloudflare dashboard → **Zero Trust → Networks → Tunnels → Create a tunnel** →
   *Cloudflared*. Name it e.g. `homelab-spirit-tracker`.
2. Copy the token from the install command it shows (the long string after `--token`).
   Skip installing the connector; it runs in the cluster.
3. Add a **public hostname**, e.g. `spirit.yourdomain.com`, service type **HTTP**, URL
   `api.spirit-tracker.svc.cluster.local:8080`.

### 4. Create the secrets

```bash
CLOUDFLARE_TUNNEL_TOKEN=<token from step 3> \
GHCR_USER=Phorbox GHCR_TOKEN=<token with read:packages> \
./deploy/create-secrets.sh
```

This generates the database passwords and a **write key**, and prints the write key once.
Keep it: on the public site anyone can browse, but adding or deleting games asks for that
key (the browser remembers it after the first time).

### 5. Point Argo CD at the app

```bash
kubectl apply -n argocd -f deploy/argocd/application.yaml
```

The first sync only succeeds after the Deploy workflow has pushed images once (it runs
after the first merge to `main`; you can also start it by hand from the Actions tab).

### 6. Check it

```bash
kubectl -n spirit-tracker get pods          # all Running, the two jobs Completed
kubectl -n argocd get application spirit-tracker
```

Then open your public hostname. To run the Playwright suite against it:

```bash
cd e2e && BASE_URL=https://spirit.yourdomain.com WRITE_KEY=<key> npx playwright test
```

## Notes

- If `main` gets branch protection later, allow GitHub Actions to push, or the Deploy
  workflow can't commit the new tags.
- Database passwords live only in the `spirit-tracker-db` secret. `create-secrets.sh` never
  overwrites it, because MySQL keeps the passwords it was first started with.
- Backups: MySQL's data is on the node's `local-path` volume under
  `/var/lib/rancher/k3s/storage`, which your nightly Proxmox backup can include.
