output "write_key" {
  description = "Key for adding or deleting games on the site. Read it with: terraform output -raw write_key"
  value       = random_password.write_key.result
  sensitive   = true
}

output "demo_password" {
  description = "Password for starting a load test on /demo (the one to put on a resume)."
  value       = local.demo_password
}

output "argocd_admin_password_command" {
  description = "Command that prints the initial Argo CD admin password."
  value       = "kubectl -n argocd get secret argocd-initial-admin-secret -o jsonpath='{.data.password}' | base64 -d"
}

output "public_address_command" {
  description = "Command that prints the site's public address once the load balancer is ready."
  value       = "kubectl -n spirit-tracker get ingress spirit-tracker -o jsonpath='{.status.loadBalancer.ingress[0]}'"
}
