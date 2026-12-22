# The API's registration in Microsoft Entra ID, which issues the login tokens. Free in every tenant.

data "azuread_client_config" "current" {}

# The Azure CLI's well-known client id, so you can get a token with az account get-access-token.
locals {
  azure_cli_client_id = "04b07795-8ddb-461a-bbee-02f9e1bf7b46"
}

resource "random_uuid" "role" {
  for_each = toset(["Website", "Staff", "Manager"])
}

resource "random_uuid" "scope" {}

resource "azuread_application" "api" {
  display_name     = "SupplyGrid API"
  sign_in_audience = "AzureADMyOrg"
  owners           = [data.azuread_client_config.current.object_id]

  api {
    # Version 2 tokens carry the API's client id as their audience, which the API checks.
    requested_access_token_version = 2

    oauth2_permission_scope {
      id                         = random_uuid.scope.result
      value                      = "access_as_user"
      type                       = "User"
      admin_consent_display_name = "Use SupplyGrid"
      admin_consent_description  = "Call the SupplyGrid API as the signed-in user."
      user_consent_display_name  = "Use SupplyGrid"
      user_consent_description   = "Call the SupplyGrid API as you."
    }
  }

  # The same roles the API uses locally. The website is an application, staff and managers are people.
  app_role {
    id                   = random_uuid.role["Website"].result
    value                = "Website"
    display_name         = "Website"
    description          = "The customer website: reserves stock and places orders."
    allowed_member_types = ["Application"]
  }

  app_role {
    id                   = random_uuid.role["Staff"].result
    value                = "Staff"
    display_name         = "Warehouse staff"
    description          = "Receives stock and dispatches orders."
    allowed_member_types = ["User"]
  }

  app_role {
    id                   = random_uuid.role["Manager"].result
    value                = "Manager"
    display_name         = "Manager"
    description          = "Everything staff can do, plus products and the audit log."
    allowed_member_types = ["User"]
  }

  lifecycle {
    ignore_changes = [identifier_uris]
  }
}

resource "azuread_application_identifier_uri" "api" {
  application_id = azuread_application.api.id
  identifier_uri = "api://${azuread_application.api.client_id}"
}

resource "azuread_service_principal" "api" {
  client_id = azuread_application.api.client_id
  owners    = [data.azuread_client_config.current.object_id]
}

resource "azuread_application_pre_authorized" "azure_cli" {
  application_id       = azuread_application.api.id
  authorized_client_id = local.azure_cli_client_id
  permission_ids       = [random_uuid.scope.result]
}

# You, as a manager, so you can try the live API.
resource "azuread_app_role_assignment" "me_manager" {
  app_role_id         = random_uuid.role["Manager"].result
  principal_object_id = data.azuread_client_config.current.object_id
  resource_object_id  = azuread_service_principal.api.object_id
}
