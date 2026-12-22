# Lets the deployment pipeline in GitHub update the Container App, with no secret stored anywhere.
# GitHub proves which repository and environment a run comes from (OpenID Connect), and Entra trusts
# exactly that, so only runs of the production environment in this repository can sign in. Free.

resource "azuread_application" "deploy" {
  display_name     = "SupplyGrid GitHub deploy"
  sign_in_audience = "AzureADMyOrg"
  owners           = [data.azuread_client_config.current.object_id]
}

resource "azuread_service_principal" "deploy" {
  client_id = azuread_application.deploy.client_id
  owners    = [data.azuread_client_config.current.object_id]
}

resource "azuread_application_federated_identity_credential" "github_production" {
  application_id = azuread_application.deploy.id
  display_name   = "github-production"
  description    = "Deployments from the production environment in ${var.github_repository}."
  audiences      = ["api://AzureADTokenExchange"]
  issuer         = "https://token.actions.githubusercontent.com"
  subject        = "repo:${var.github_repository}:environment:production"
}

# Only the Container App, nothing else in the subscription.
resource "azurerm_role_assignment" "deploy" {
  scope                = azurerm_container_app.api.id
  role_definition_name = "Contributor"
  principal_id         = azuread_service_principal.deploy.object_id
  principal_type       = "ServicePrincipal"
}
