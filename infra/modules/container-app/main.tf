# SPDX-License-Identifier: AGPL-3.0-only

# Azure Container Apps hosts the MCP server image (scale to zero, managed identity, no secrets in settings).

variable "name_prefix" {
  type = string
}

variable "location" {
  type = string
}

variable "resource_group_name" {
  type = string
}

variable "image" {
  type        = string
  description = "Full image reference pinned by digest, for example registry.example/d365tools-mcp@sha256:..."

  validation {
    condition     = can(regex("@sha256:[a-f0-9]{64}$", var.image))
    error_message = "image must be pinned by digest (@sha256:<64 hex digits>)."
  }
}

variable "identity_id" {
  type = string
}

variable "identity_client_id" {
  type = string
}

variable "subnet_id" {
  type = string
}

variable "log_analytics_workspace_id" {
  type = string
}

variable "min_replicas" {
  type    = number
  default = 0

  validation {
    condition     = var.min_replicas >= 0 && var.min_replicas <= 10
    error_message = "min_replicas must be between 0 and 10."
  }
}

variable "max_replicas" {
  type    = number
  default = 2

  validation {
    condition     = var.max_replicas >= 1 && var.max_replicas <= 10
    error_message = "max_replicas must be between 1 and 10."
  }
}

variable "tags" {
  type    = map(string)
  default = {}
}

resource "azurerm_container_app_environment" "this" {
  name                       = "${var.name_prefix}-cae"
  location                   = var.location
  resource_group_name        = var.resource_group_name
  log_analytics_workspace_id = var.log_analytics_workspace_id
  infrastructure_subnet_id   = var.subnet_id
  tags                       = var.tags
}

resource "azurerm_container_app" "mcp" {
  name                         = "${var.name_prefix}-mcp"
  container_app_environment_id = azurerm_container_app_environment.this.id
  resource_group_name          = var.resource_group_name
  revision_mode                = "Single"
  tags                         = var.tags

  identity {
    type         = "UserAssigned"
    identity_ids = [var.identity_id]
  }

  template {
    min_replicas = var.min_replicas
    max_replicas = var.max_replicas

    container {
      name   = "mcp"
      image  = var.image
      cpu    = 0.25
      memory = "0.5Gi"

      # Managed identity selection only; no secret values.
      env {
        name  = "AZURE_CLIENT_ID"
        value = var.identity_client_id
      }
    }
  }
}
