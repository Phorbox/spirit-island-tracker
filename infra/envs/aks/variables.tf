variable "subscription_id" {
  description = "Azure subscription to create everything in (az account show --query id -o tsv)."
  type        = string
}

variable "name" {
  description = "Name for the resource group and cluster."
  type        = string
  default     = "spirit-tracker"
}

variable "location" {
  type    = string
  default = "southcentralus"
}

variable "node_vm_size" {
  type    = string
  default = "Standard_D2s_v5"
}

variable "node_count" {
  type    = number
  default = 1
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
