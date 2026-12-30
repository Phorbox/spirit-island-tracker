variable "kubeconfig" {
  type    = string
  default = "~/.kube/config"
}

variable "kube_context" {
  description = "kubeconfig context of the target cluster (kubectl config get-contexts)."
  type        = string
}

variable "overlay" {
  description = "local for kind/Docker Desktop, homelab for the k3s cluster."
  type        = string
  default     = "local"
}

variable "target_revision" {
  description = "Branch, tag or commit Argo CD follows."
  type        = string
  default     = "main"
}

variable "cloudflare_tunnel_token" {
  description = "Homelab only. Pass with TF_VAR_cloudflare_tunnel_token, never on the command line."
  type        = string
  default     = null
  sensitive   = true
}

variable "demo_password" {
  description = "Password for starting a load test on /demo (goes on a resume). Null: three random words."
  type        = string
  default     = null
}
