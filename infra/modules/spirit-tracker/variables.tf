variable "overlay" {
  description = "Which deploy/overlays/<name> Argo CD syncs: aks, eks, homelab or local."
  type        = string
  validation {
    condition     = contains(["aks", "eks", "homelab", "local"], var.overlay)
    error_message = "overlay must be one of: aks, eks, homelab, local."
  }
}

variable "repo_url" {
  description = "Git repository Argo CD reads the manifests from."
  type        = string
  default     = "https://github.com/Phorbox/spirit-island-tracker.git"
}

variable "target_revision" {
  description = "Branch, tag or commit Argo CD follows."
  type        = string
  default     = "main"
}

variable "cloudflare_tunnel_token" {
  description = "Only for the homelab overlay, which publishes the site through a Cloudflare Tunnel."
  type        = string
  default     = null
  sensitive   = true
}

variable "demo_password" {
  description = "Password for starting a load test on /demo. Null: Terraform picks three random words."
  type        = string
  default     = null
}

variable "argocd_chart_version" {
  description = "argo-cd Helm chart version."
  type        = string
  default     = "10.20.12"
}

variable "argocd_apps_chart_version" {
  description = "argocd-apps Helm chart version."
  type        = string
  default     = "2.0.10"
}
