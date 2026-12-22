output "api_url" {
  description = "The API's public address."
  value       = "https://${azurerm_container_app.api.ingress[0].fqdn}"
}

output "resource_group" {
  value = azurerm_resource_group.main.name
}

output "sql_server" {
  value = azurerm_mssql_server.main.name
}

output "container_app" {
  value = azurerm_container_app.api.name
}

output "token_command" {
  description = "Gets a login token for the live API, as you."
  value       = "az account get-access-token --scope api://${azuread_application.api.client_id}/access_as_user --query accessToken -o tsv"
}

# Not secrets: they say which identity to use, and only GitHub runs of this repository can use it.
output "github_variables" {
  description = "The repository variables the deployment pipeline needs."
  value = {
    AZURE_CLIENT_ID       = azuread_application.deploy.client_id
    AZURE_TENANT_ID       = data.azurerm_client_config.current.tenant_id
    AZURE_SUBSCRIPTION_ID = var.subscription_id
  }
}
