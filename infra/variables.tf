variable "subscription_id" {
  description = "The Azure subscription to create SupplyGrid in. See: az account show --query id"
  type        = string
}

variable "alert_email" {
  description = "Where the budget alert is sent."
  type        = string

  validation {
    condition     = can(regex("^[^@ ]+@[^@ ]+\\.[^@ ]+$", var.alert_email))
    error_message = "alert_email must be an email address."
  }
}

variable "location" {
  description = "The Azure region. UK South is close to the UK and offers every free allowance used here."
  type        = string
  default     = "uksouth"
}

variable "monthly_budget" {
  description = "The monthly budget, in the subscription's billing currency. The expected cost is 0."
  type        = number
  default     = 5

  validation {
    condition     = var.monthly_budget > 0 && var.monthly_budget <= 20
    error_message = "monthly_budget must be more than 0 and at most 20."
  }
}

variable "api_image" {
  description = "The image to start with. After that, every merge to main deploys a new one (.github/workflows/deploy.yml)."
  type        = string
  default     = "ghcr.io/jainiltailor/supplygrid-api:latest"
}

variable "github_repository" {
  description = "The GitHub repository allowed to deploy, as owner/name."
  type        = string
  default     = "jainiltailor/SupplyGrid"
}
