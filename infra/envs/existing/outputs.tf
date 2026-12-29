output "write_key" {
  value     = module.app.write_key
  sensitive = true
}

output "argocd_admin_password_command" {
  value = module.app.argocd_admin_password_command
}
