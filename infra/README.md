# Infrastructure (Terraform)

One app module, one root module per place the app can run. Switching provider means running
`terraform apply` in a different folder; the app module and the Kubernetes manifests don't change.

```
infra/
  modules/spirit-tracker/   provider-agnostic: Argo CD, the app's secrets, and an Argo CD
                            Application that syncs deploy/overlays/<overlay>
  envs/aks/                 Azure: resource group + AKS cluster  -> overlay "aks"
  envs/eks/                 AWS:   VPC + EKS Auto Mode cluster   -> overlay "eks"
  envs/existing/            any cluster in your kubeconfig        -> overlay "local" or "homelab"
```

```mermaid
flowchart LR
    subgraph envs[infra/envs: pick one]
      AKS[aks] & EKS[eks] & EX[existing]
    end
    envs -->|cluster credentials| M[modules/spirit-tracker]
    M -->|Helm| Argo[Argo CD]
    Argo -->|syncs| O[deploy/overlays/&lt;provider&gt;]
```

What differs between providers is kept small and in two places:

| | Cluster (Terraform root) | Overlay (Kustomize) |
|---|---|---|
| **aks** | AKS, one `Standard_D2s_v5` node, app routing add-on | `managed-csi` disks, Ingress class `webapprouting.kubernetes.azure.com` |
| **eks** | VPC + EKS Auto Mode | `gp3` StorageClass, internet-facing ALB Ingress |
| **local** | kind or Docker Desktop (you create it) | locally built `:local` images, no public access |
| **homelab** | k3s on Proxmox (built separately) | `local-path` disks, Cloudflare Tunnel |

## Deploy

```bash
# Azure
az login
cd infra/envs/aks
terraform init
terraform apply -var subscription_id=$(az account show --query id -o tsv)

# AWS
aws sso login            # or aws configure
cd infra/envs/eks
terraform init
terraform apply

# A local kind cluster
kind create cluster --name spirit-tracker
docker compose build && docker build -t spirit-tracker-db-migrate:local db
kind load docker-image --name spirit-tracker spirit-tracker-api:local spirit-tracker-stats:local spirit-tracker-db-migrate:local
cd infra/envs/existing
terraform init
terraform apply -var kube_context=kind-spirit-tracker -var overlay=local
```

Argo CD follows `main` by default. To try a branch first, add `-var target_revision=<branch>`.

After `apply`:

```bash
terraform output kubeconfig_command          # aks/eks: point kubectl at the new cluster
terraform output -raw write_key              # needed to add or delete games on the site
terraform output public_address_command      # the load balancer's address, once it's ready
```

The first sync takes a few minutes: MySQL and Kafka start, the migration and topic jobs run,
then the API and stats service roll out.

## Switching provider

Bring up the new one, check it, then tear down the old one:

```bash
terraform -chdir=infra/envs/eks apply
# ...check the site on EKS...
terraform -chdir=infra/envs/aks destroy
```

Data doesn't move with it: each cluster has its own MySQL volume. To carry games across,
`mysqldump` the `spirit_tracker` database from the old cluster and load it into the new one
before you destroy. The stats database rebuilds itself from the Kafka topic, so it doesn't need copying.

## Adding a provider (GKE, DigitalOcean, ...)

1. `deploy/overlays/<name>/kustomization.yaml`: base, the `ingress` component, and patches
   for the provider's storage class and ingress class (copy `aks` as a starting point).
2. Add `<name>` to the `overlay` validation in `modules/spirit-tracker/variables.tf`, and to
   the overlay loop in `.github/workflows/deploy.yml`.
3. `infra/envs/<name>/`: build a cluster, configure the `kubernetes` and `helm` providers from
   it, and call `../../modules/spirit-tracker` with `overlay = "<name>"`.

## Notes

- **State** is local (`terraform.tfstate` in each env folder, git-ignored) and holds the
  generated passwords. For anything long-lived, move it to a remote backend: an
  `azurerm` storage account for AKS, or S3 for EKS.
- **Single apply** builds the cluster and installs onto it in one run, because the
  `kubernetes`/`helm` providers read the cluster's outputs. If you change something that
  replaces the cluster, run `terraform apply -target=module.app` again afterwards, or apply
  in two steps.
- **Secrets**: Terraform creates the database secret only once. Don't rotate it by
  re-creating it, or the apps get locked out of MySQL, which keeps its first passwords.
- **Cost**: `terraform destroy` removes everything, including the disks. The EKS
  StorageClass uses `reclaimPolicy: Retain`, so delete leftover EBS volumes by hand if you
  don't need the data.
