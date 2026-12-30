# Any cluster you already have a kubeconfig context for: kind or Docker Desktop on this
# PC (overlay "local"), or the homelab k3s cluster (overlay "homelab").
#   terraform init
#   terraform apply -var kube_context=kind-spirit-tracker -var overlay=local

terraform {
  required_version = ">= 1.6"
  required_providers {
    kubernetes = { source = "hashicorp/kubernetes", version = ">= 2.38" }
    helm       = { source = "hashicorp/helm", version = ">= 3.0" }
  }
}

provider "kubernetes" {
  config_path    = pathexpand(var.kubeconfig)
  config_context = var.kube_context
}

provider "helm" {
  kubernetes = {
    config_path    = pathexpand(var.kubeconfig)
    config_context = var.kube_context
  }
}

module "app" {
  source                  = "../../modules/spirit-tracker"
  demo_password           = var.demo_password
  overlay                 = var.overlay
  target_revision         = var.target_revision
  cloudflare_tunnel_token = var.cloudflare_tunnel_token
}
