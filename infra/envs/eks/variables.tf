variable "name" {
  description = "Name for the VPC and cluster."
  type        = string
  default     = "spirit-tracker"
}

variable "region" {
  type    = string
  default = "us-east-2"
}

variable "kubernetes_version" {
  type    = string
  default = "1.34"
}

variable "metrics_server_chart_version" {
  description = "metrics-server Helm chart (CPU metrics for the API's autoscaler)."
  type        = string
  default     = "3.14.0"
}

variable "target_revision" {
  description = "Branch, tag or commit Argo CD follows."
  type        = string
  default     = "main"
}

variable "demo_password" {
  description = "Password for starting a load test on /demo (goes on a resume). Null: three random words."
  type        = string
  default     = null
}
