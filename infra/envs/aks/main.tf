# Azure: a small AKS cluster, then the app on it.
#   az login
#   terraform init && terraform apply
# Rough cost at the defaults: one Standard_D2s_v5 node (~$70/mo), free control plane,
# two 2 GiB managed disks and a public IP for the ingress. `terraform destroy` removes it all.

terraform {
  required_version = ">= 1.6"
  required_providers {
    azurerm    = { source = "hashicorp/azurerm", version = "~> 4.0" }
    kubernetes = { source = "hashicorp/kubernetes", version = ">= 2.38" }
    helm       = { source = "hashicorp/helm", version = ">= 3.0" }
  }
}

provider "azurerm" {
  features {}
  subscription_id = var.subscription_id
}

resource "azurerm_resource_group" "this" {
  name     = var.name
  location = var.location
}

resource "azurerm_kubernetes_cluster" "this" {
  name                = var.name
  location            = azurerm_resource_group.this.location
  resource_group_name = azurerm_resource_group.this.name
  dns_prefix          = var.name
  sku_tier            = "Free"

  default_node_pool {
    name       = "system"
    vm_size    = var.node_vm_size
    node_count = var.node_count
  }

  identity {
    type = "SystemAssigned"
  }

  # Managed NGINX ingress controller; the aks overlay's Ingress uses its class.
  web_app_routing {
    dns_zone_ids = []
  }
}

locals {
  kube = azurerm_kubernetes_cluster.this.kube_config[0]
}

provider "kubernetes" {
  host                   = local.kube.host
  client_certificate     = base64decode(local.kube.client_certificate)
  client_key             = base64decode(local.kube.client_key)
  cluster_ca_certificate = base64decode(local.kube.cluster_ca_certificate)
}

provider "helm" {
  kubernetes = {
    host                   = local.kube.host
    client_certificate     = base64decode(local.kube.client_certificate)
    client_key             = base64decode(local.kube.client_key)
    cluster_ca_certificate = base64decode(local.kube.cluster_ca_certificate)
  }
}

module "app" {
  source          = "../../modules/spirit-tracker"
  demo_password   = var.demo_password
  overlay         = "aks"
  target_revision = var.target_revision
}
