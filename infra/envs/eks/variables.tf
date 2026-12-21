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

variable "target_revision" {
  description = "Branch, tag or commit Argo CD follows."
  type        = string
  default     = "main"
}
