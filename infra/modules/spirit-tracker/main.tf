# Installs the app on any Kubernetes cluster, whatever the provider:
#   1. Argo CD (Helm chart)
#   2. The secrets the app needs (generated passwords and write key)
#   3. An Argo CD Application that syncs deploy/overlays/<overlay> from GitHub
#
# The calling root module configures the kubernetes and helm providers for its cluster.
# Everything provider-specific lives in the overlay (storage class, ingress class) and in
# the root module (how the cluster is built), so switching providers never touches this.

terraform {
  required_version = ">= 1.6"
  required_providers {
    kubernetes = { source = "hashicorp/kubernetes", version = ">= 2.38" }
    helm       = { source = "hashicorp/helm", version = ">= 3.0" }
    random     = { source = "hashicorp/random", version = ">= 3.6" }
  }
}

locals {
  namespace = "spirit-tracker"
}

resource "helm_release" "argocd" {
  name             = "argocd"
  repository       = "https://argoproj.github.io/argo-helm"
  chart            = "argo-cd"
  version          = var.argocd_chart_version
  namespace        = "argocd"
  create_namespace = true
  wait             = true
  timeout          = 900

  # Small footprint: no HA, no Dex (log in with the generated admin password).
  values = [yamlencode({
    dex           = { enabled = false }
    notifications = { enabled = false }
  })]
}

# Argo CD would create the namespace itself, but the secrets must exist before the first
# sync, so Terraform creates it. Argo CD adopts it and adds its own labels.
resource "kubernetes_namespace_v1" "app" {
  metadata {
    name = local.namespace
  }
  lifecycle {
    ignore_changes = [metadata[0].labels, metadata[0].annotations]
  }
}

resource "random_password" "db" {
  for_each = toset(["root-password", "tracker-password", "stats-password"])
  length   = 32
  special  = false
}

resource "random_password" "write_key" {
  length  = 32
  special = false
}

# MySQL keeps the passwords it first started with. Don't replace this secret once the
# database exists; Terraform only creates it.
resource "kubernetes_secret_v1" "db" {
  metadata {
    name      = "spirit-tracker-db"
    namespace = kubernetes_namespace_v1.app.metadata[0].name
  }
  data = { for k, p in random_password.db : k => p.result }
}

# Password for starting a load test on /demo. It's meant to be shared (on a resume), so
# it's three memorable words rather than a strong secret, and it unlocks nothing else.
resource "random_pet" "demo_password" {
  length = 3
}

locals {
  demo_password = coalesce(var.demo_password, random_pet.demo_password.id)
}

resource "kubernetes_secret_v1" "app" {
  metadata {
    name      = "spirit-tracker-app"
    namespace = kubernetes_namespace_v1.app.metadata[0].name
  }
  data = {
    "write-key"     = random_password.write_key.result
    "demo-password" = local.demo_password
  }
}

resource "kubernetes_secret_v1" "cloudflared" {
  count = var.cloudflare_tunnel_token == null ? 0 : 1
  metadata {
    name      = "cloudflared"
    namespace = kubernetes_namespace_v1.app.metadata[0].name
  }
  data = { token = var.cloudflare_tunnel_token }
}

# The Application is installed with the argocd-apps chart rather than kubernetes_manifest,
# so `terraform plan` works before Argo CD's CRDs exist.
resource "helm_release" "app" {
  name       = "spirit-tracker"
  repository = "https://argoproj.github.io/argo-helm"
  chart      = "argocd-apps"
  version    = var.argocd_apps_chart_version
  namespace  = "argocd"

  values = [yamlencode({
    applications = {
      spirit-tracker = {
        namespace = "argocd"
        project   = "default"
        source = {
          repoURL        = var.repo_url
          targetRevision = var.target_revision
          path           = "deploy/overlays/${var.overlay}"
        }
        destination = {
          server    = "https://kubernetes.default.svc"
          namespace = local.namespace
        }
        syncPolicy = {
          automated   = { prune = true, selfHeal = true }
          syncOptions = ["CreateNamespace=true"]
          retry = {
            limit   = 5
            backoff = { duration = "30s", factor = 2, maxDuration = "5m" }
          }
        }
      }
    }
  })]

  depends_on = [
    helm_release.argocd,
    kubernetes_secret_v1.db,
    kubernetes_secret_v1.app,
  ]
}
