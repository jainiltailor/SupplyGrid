data "azurerm_client_config" "current" {}

data "azurerm_subscription" "current" {}

# Azure names some resources from one shared namespace, so a short random suffix keeps them unique.
resource "random_string" "suffix" {
  length  = 5
  upper   = false
  special = false
}

locals {
  name   = "supplygrid"
  suffix = random_string.suffix.result
  tags = {
    project = "SupplyGrid"
    purpose = "portfolio prototype"
  }

  # SupplyGrid listens on 8080. The Microsoft sample image, useful for testing the setup, listens on 80.
  api_port = startswith(var.api_image, "mcr.microsoft.com/k8se/quickstart") ? 80 : 8080
}

resource "azurerm_resource_group" "main" {
  name     = "rg-${local.name}"
  location = var.location
  tags     = local.tags
}

# The identity the API uses to sign in to the database, so there is no database password anywhere.
resource "azurerm_user_assigned_identity" "api" {
  name                = "id-${local.name}-api"
  resource_group_name = azurerm_resource_group.main.name
  location            = azurerm_resource_group.main.location
  tags                = local.tags
}

resource "azurerm_mssql_server" "main" {
  name                          = "sql-${local.name}-${local.suffix}"
  resource_group_name           = azurerm_resource_group.main.name
  location                      = azurerm_resource_group.main.location
  version                       = "12.0"
  minimum_tls_version           = "1.2"
  public_network_access_enabled = true

  # Entra sign-in only. The API's identity is the administrator, because it applies the migrations.
  azuread_administrator {
    login_username              = azurerm_user_assigned_identity.api.name
    object_id                   = azurerm_user_assigned_identity.api.principal_id
    tenant_id                   = data.azurerm_client_config.current.tenant_id
    azuread_authentication_only = true
  }

  tags = local.tags
}

# Lets Azure services reach the server, because Container Apps on the free plan has no fixed address.
# Every sign-in still needs an Entra identity with access, as there are no passwords.
resource "azurerm_mssql_firewall_rule" "azure_services" {
  name             = "AllowAzureServices"
  server_id        = azurerm_mssql_server.main.id
  start_ip_address = "0.0.0.0"
  end_ip_address   = "0.0.0.0"
}

# The Azure SQL Database free offer: 100,000 vCore seconds, 32 GB of data and 32 GB of backups a month,
# one per subscription. With AutoPause, the database pauses until next month when the free amount runs
# out, instead of charging. It also pauses itself after 15 minutes without use. These are exactly the
# settings in Microsoft's own example, and tests/free.tftest.hcl fails if any of them changes.
resource "azapi_resource" "database" {
  type      = "Microsoft.Sql/servers/databases@2023-08-01"
  name      = local.name
  parent_id = azurerm_mssql_server.main.id
  location  = azurerm_resource_group.main.location
  tags      = local.tags

  body = {
    sku = {
      name     = "GP_S_Gen5"
      tier     = "GeneralPurpose"
      family   = "Gen5"
      capacity = 2
    }
    properties = {
      createMode                       = "Default"
      maxSizeBytes                     = 34359738368
      requestedBackupStorageRedundancy = "Local"
      useFreeLimit                     = true
      freeLimitExhaustionBehavior      = "AutoPause"
    }
  }
}

# Consumption only: no dedicated workload profile, which would add a management fee. No Log Analytics
# workspace either, because stored logs can cost money. Live logs still work:
#   az containerapp logs show --name ca-supplygrid-api --resource-group rg-supplygrid --follow
resource "azurerm_container_app_environment" "main" {
  name                = "cae-${local.name}"
  resource_group_name = azurerm_resource_group.main.name
  location            = azurerm_resource_group.main.location
  tags                = local.tags
}

# The API, with the order event worker inside it. It sleeps (0 replicas) when nobody uses it, so it
# stays within the free monthly allowance of 180,000 vCPU seconds and 360,000 GiB seconds.
resource "azurerm_container_app" "api" {
  name                         = "ca-${local.name}-api"
  resource_group_name          = azurerm_resource_group.main.name
  container_app_environment_id = azurerm_container_app_environment.main.id
  revision_mode                = "Single"
  tags                         = local.tags

  identity {
    type         = "UserAssigned"
    identity_ids = [azurerm_user_assigned_identity.api.id]
  }

  ingress {
    external_enabled = true
    target_port      = local.api_port
    traffic_weight {
      latest_revision = true
      percentage      = 100
    }
  }

  template {
    min_replicas = 0
    max_replicas = 1

    container {
      name   = "api"
      image  = var.api_image
      cpu    = 0.25
      memory = "0.5Gi"

      env {
        name  = "ConnectionStrings__Database"
        value = "Server=tcp:${azurerm_mssql_server.main.fully_qualified_domain_name},1433;Database=${local.name};Authentication=Active Directory Managed Identity;User Id=${azurerm_user_assigned_identity.api.client_id};Encrypt=True;Connect Timeout=60"
      }
      # One small instance, so the API applies migrations when it starts. Task 16 may move this into the pipeline.
      env {
        name  = "Database__MigrateOnStartup"
        value = "true"
      }
      env {
        name  = "Authentication__Mode"
        value = "Entra"
      }
      env {
        name  = "Authentication__Entra__TenantId"
        value = data.azurerm_client_config.current.tenant_id
      }
      env {
        name  = "Authentication__Entra__Audience"
        value = azuread_application.api.client_id
      }
      env {
        name  = "Worker__RunInApi"
        value = "true"
      }
    }
  }

  # The deployment pipeline changes the image on every release, so Terraform must not change it back.
  lifecycle {
    ignore_changes = [template[0].container[0].image]
  }
}

# An email when spending reaches half the budget, all of it, or is forecast to pass it.
resource "azurerm_consumption_budget_subscription" "main" {
  name            = "budget-${local.name}"
  subscription_id = data.azurerm_subscription.current.id
  amount          = var.monthly_budget
  time_grain      = "Monthly"

  time_period {
    start_date = formatdate("YYYY-MM-01'T'00:00:00Z", plantimestamp())
  }

  notification {
    operator       = "GreaterThanOrEqualTo"
    threshold      = 50
    threshold_type = "Actual"
    contact_emails = [var.alert_email]
  }

  notification {
    operator       = "GreaterThanOrEqualTo"
    threshold      = 100
    threshold_type = "Actual"
    contact_emails = [var.alert_email]
  }

  notification {
    operator       = "GreaterThanOrEqualTo"
    threshold      = 100
    threshold_type = "Forecasted"
    contact_emails = [var.alert_email]
  }

  # The start date is fixed when the budget is created, so later plans do not try to change it.
  lifecycle {
    ignore_changes = [time_period]
  }
}
