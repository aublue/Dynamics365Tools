# SPDX-License-Identifier: AGPL-3.0-only

terraform {
  required_version = ">= 1.9.0, < 2.0.0"

  required_providers {
    azurerm = {
      source  = "hashicorp/azurerm"
      version = "= 4.81.0"
    }
  }

  # Remote state: see backend.hcl.example. Passed with: tofu init -backend-config=backend.hcl
  backend "azurerm" {}
}

provider "azurerm" {
  features {}
  subscription_id     = var.subscription_id
  storage_use_azuread = true
}

variable "subscription_id" {
  type        = string
  description = "Target subscription id (set in a local, uncommitted tfvars file)."
}

variable "tenant_id" {
  type = string
}

variable "workload" {
  type    = string
  default = "d365tools"

  validation {
    condition     = can(regex("^[a-z][a-z0-9]{2,11}$", var.workload))
    error_message = "workload must be 3-12 lowercase letters or digits."
  }
}

variable "environment" {
  type    = string
  default = "dev"

  validation {
    condition     = contains(["dev", "test", "prod"], var.environment)
    error_message = "environment must be dev, test or prod."
  }
}

variable "location" {
  type    = string
  default = "westeurope"
}

variable "image" {
  type        = string
  description = "MCP server image reference pinned by digest."
}

variable "mcp_audience" {
  type        = string
  description = "Application id URI (and/or client id) of the MCP server app registration; tokens must carry it."
}

variable "mcp_required_role" {
  type        = string
  default     = "Mcp.Read"
  description = "App role that callers of the MCP server must hold."
}

variable "dataverse_url" {
  type        = string
  description = "URL of the Dataverse environment the server reads."
}

locals {
  # Naming convention: <workload>-<environment>-<resource type suffix>.
  prefix = "${var.workload}-${var.environment}"
  tags = {
    workload    = var.workload
    environment = var.environment
    managed_by  = "opentofu"
  }
}

resource "azurerm_resource_group" "this" {
  name     = "${local.prefix}-rg"
  location = var.location
  tags     = local.tags
}

module "logs" {
  source              = "../../modules/log-analytics"
  name                = "${local.prefix}-log"
  location            = var.location
  resource_group_name = azurerm_resource_group.this.name
  tags                = local.tags
}

module "identity" {
  source              = "../../modules/identity"
  name                = "${local.prefix}-id"
  location            = var.location
  resource_group_name = azurerm_resource_group.this.name
  tags                = local.tags
}

module "vault" {
  source                      = "../../modules/key-vault"
  name                        = "${local.prefix}-kv"
  location                    = var.location
  resource_group_name         = azurerm_resource_group.this.name
  tenant_id                   = var.tenant_id
  secrets_reader_principal_id = module.identity.principal_id
  log_analytics_workspace_id  = module.logs.id
  tags                        = local.tags
}

module "network" {
  source              = "../../modules/network"
  name_prefix         = local.prefix
  location            = var.location
  resource_group_name = azurerm_resource_group.this.name
  tags                = local.tags
}

module "app" {
  source                     = "../../modules/container-app"
  name_prefix                = local.prefix
  location                   = var.location
  resource_group_name        = azurerm_resource_group.this.name
  image                      = var.image
  identity_id                = module.identity.id
  identity_client_id         = module.identity.client_id
  subnet_id                  = module.network.apps_subnet_id
  log_analytics_workspace_id = module.logs.id
  auth_tenant_id             = var.tenant_id
  auth_audience              = var.mcp_audience
  auth_required_role         = var.mcp_required_role
  dataverse_url              = var.dataverse_url
  dataverse_environment_type = "Dev"
  tags                       = local.tags
}
