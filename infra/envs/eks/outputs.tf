output "kubeconfig_command" {
  value = "aws eks update-kubeconfig --region ${var.region} --name ${module.eks.cluster_name}"
}

output "write_key" {
  value     = module.app.write_key
  sensitive = true
}

output "argocd_admin_password_command" {
  value = module.app.argocd_admin_password_command
}

output "public_address_command" {
  value = module.app.public_address_command
}

output "demo_password" {
  description = "Password for starting a load test on /demo."
  value       = module.app.demo_password
}
