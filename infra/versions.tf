terraform {
  required_version = ">= 1.15.0"

  required_providers {
    azurerm = {
      source  = "hashicorp/azurerm"
      version = "~> 5.16"
    }
    azuread = {
      source  = "hashicorp/azuread"
      version = "~> 3.10"
    }
    # For the one setting azurerm cannot set yet: the free offer on the database.
    azapi = {
      source  = "Azure/azapi"
      version = "~> 2.14"
    }
    random = {
      source  = "hashicorp/random"
      version = "~> 3.9"
    }
  }

  # The state stays on this computer (infra/terraform.tfstate, ignored by Git). It holds no passwords,
  # because nothing here uses one. A shared state needs a storage account, which costs money.
}

provider "azurerm" {
  features {}
  subscription_id = var.subscription_id
}

provider "azuread" {}

provider "azapi" {
  subscription_id = var.subscription_id
}
