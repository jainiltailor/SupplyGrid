# Checks, without signing in to Azure, that every setting that decides the cost is the free one.
# Run with: terraform test. CI runs it on every pull request.

mock_provider "azurerm" {
  mock_data "azurerm_client_config" {
    defaults = {
      tenant_id = "11111111-1111-1111-1111-111111111111"
    }
  }
  mock_data "azurerm_subscription" {
    defaults = {
      id = "/subscriptions/00000000-0000-0000-0000-000000000000"
    }
  }
}

mock_provider "azuread" {
  mock_data "azuread_client_config" {
    defaults = {
      object_id = "22222222-2222-2222-2222-222222222222"
    }
  }
}

mock_provider "azapi" {}

mock_provider "random" {}

variables {
  subscription_id = "00000000-0000-0000-0000-000000000000"
  alert_email     = "alerts@example.com"
}

run "everything_uses_a_free_allowance" {
  command = plan

  # The database: the free offer, and pause instead of charging when it runs out.
  assert {
    condition     = azapi_resource.database.body.properties.useFreeLimit == true
    error_message = "The database must use the free offer (useFreeLimit = true)."
  }
  assert {
    condition     = azapi_resource.database.body.properties.freeLimitExhaustionBehavior == "AutoPause"
    error_message = "The database must pause, not bill, when the free amount runs out."
  }
  assert {
    condition     = azapi_resource.database.body.sku.name == "GP_S_Gen5" && azapi_resource.database.body.sku.capacity == 2
    error_message = "The free offer is General Purpose serverless, Gen5, 2 vCores."
  }
  assert {
    condition     = azapi_resource.database.body.properties.requestedBackupStorageRedundancy == "Local"
    error_message = "Backups must be local, as in the free offer."
  }

  # The API: one small replica at most, and none when nobody uses it.
  assert {
    condition     = azurerm_container_app.api.template[0].min_replicas == 0
    error_message = "The API must sleep when unused (min_replicas = 0), or it uses up the free allowance."
  }
  assert {
    condition     = azurerm_container_app.api.template[0].max_replicas == 1
    error_message = "At most one API replica."
  }
  assert {
    condition     = azurerm_container_app.api.template[0].container[0].cpu <= 0.25 && azurerm_container_app.api.template[0].container[0].memory == "0.5Gi"
    error_message = "The API must stay at 0.25 vCPU and 0.5 GiB."
  }
  assert {
    condition     = length(azurerm_container_app.api.template[0].container) == 1
    error_message = "One container only: the worker runs inside the API."
  }

  # The environment: consumption only, so there is no management fee.
  assert {
    condition     = length(azurerm_container_app_environment.main.workload_profile) == 0
    error_message = "No dedicated workload profiles: they have a monthly fee."
  }

  # The budget alert.
  assert {
    condition     = azurerm_consumption_budget_subscription.main.amount <= 5 && length(azurerm_consumption_budget_subscription.main.notification) == 3
    error_message = "The budget alert must be at most 5, with three notifications."
  }
}

run "a_budget_over_20_is_refused" {
  command = plan

  variables {
    monthly_budget = 25
  }

  expect_failures = [var.monthly_budget]
}
