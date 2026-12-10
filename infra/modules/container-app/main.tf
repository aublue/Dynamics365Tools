# SPDX-License-Identifier: AGPL-3.0-only

# Azure Container Apps hosts the MCP server image (scale to zero, managed identity, no secrets in settings).
# The server speaks MCP over Streamable HTTP at /mcp behind Entra ID bearer authentication (ADR 0048).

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

variable "port" {
  type        = number
  default     = 8080
  description = "Container port of the HTTP server (DVT_MCP_HTTP_PORT)."

  validation {
    condition     = var.port >= 1024 && var.port <= 65535
    error_message = "port must be an unprivileged port (1024-65535)."
  }
}

variable "external_ingress" {
  type        = bool
  default     = false
  description = "Expose the server outside the Container Apps environment. Default: internal ingress only."
}

variable "auth_tenant_id" {
  type        = string
  description = "Entra tenant whose access tokens are accepted (DVT_MCP_HTTP_TENANT_ID)."

  validation {
    condition     = can(regex("^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$", var.auth_tenant_id))
    error_message = "auth_tenant_id must be a tenant GUID."
  }
}

variable "auth_audience" {
  type        = string
  description = "Accepted token audience(s), comma-separated: application id URI and/or client id of the server app registration."

  validation {
    condition     = length(trimspace(var.auth_audience)) > 0
    error_message = "auth_audience must not be empty."
  }
}

variable "auth_required_role" {
  type        = string
  default     = null
  description = "App role an app-only caller must hold (DVT_MCP_HTTP_REQUIRED_ROLE)."
}

variable "auth_required_scope" {
  type        = string
  default     = null
  description = "Delegated scope a user caller must hold (DVT_MCP_HTTP_REQUIRED_SCOPE)."
}

variable "resource_url" {
  type        = string
  default     = null
  description = "Public URL of the MCP endpoint for the protected resource metadata; inferred from the request when unset."
}

variable "rate_limit" {
  type        = number
  default     = null
  description = "MCP requests per caller and minute; the server default applies when unset."
}

variable "dataverse_url" {
  type        = string
  description = "Dataverse environment URL (DVT_MCP_HTTP_DATAVERSE_URL)."

  validation {
    condition     = startswith(var.dataverse_url, "https://")
    error_message = "dataverse_url must be an https URL."
  }
}

variable "dataverse_environment_type" {
  type        = string
  description = "Role of the Dataverse environment; Prod keeps the production write guard active."

  validation {
    condition     = contains(["Dev", "Build", "Test", "Prod"], var.dataverse_environment_type)
    error_message = "dataverse_environment_type must be Dev, Build, Test or Prod."
  }
}

variable "tags" {
  type    = map(string)
  default = {}
}

locals {
  # Non-secret settings only. Unset optional values are left out, so the server defaults apply.
  mcp_settings = {
    for name, value in {
      AZURE_CLIENT_ID               = var.identity_client_id
      DVT_MCP_HTTP_PORT             = tostring(var.port)
      DVT_MCP_HTTP_AUTH             = "ManagedIdentity"
      DVT_MCP_HTTP_TENANT_ID        = var.auth_tenant_id
      DVT_MCP_HTTP_AUDIENCE         = var.auth_audience
      DVT_MCP_HTTP_REQUIRED_ROLE    = var.auth_required_role
      DVT_MCP_HTTP_REQUIRED_SCOPE   = var.auth_required_scope
      DVT_MCP_HTTP_RESOURCE         = var.resource_url
      DVT_MCP_HTTP_RATE_LIMIT       = var.rate_limit == null ? null : tostring(var.rate_limit)
      DVT_MCP_HTTP_DATAVERSE_URL    = var.dataverse_url
      DVT_MCP_HTTP_ENVIRONMENT_TYPE = var.dataverse_environment_type
    } : name => value if value != null
  }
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

  # Internal by default: reachable only inside the Container Apps environment. HTTPS only.
  ingress {
    external_enabled           = var.external_ingress
    target_port                = var.port
    transport                  = "http"
    allow_insecure_connections = false

    traffic_weight {
      percentage      = 100
      latest_revision = true
    }
  }

  template {
    min_replicas = var.min_replicas
    max_replicas = var.max_replicas

    container {
      name   = "mcp"
      image  = var.image
      cpu    = 0.25
      memory = "0.5Gi"

      # Managed identity selection and authentication settings only; no secret values.
      dynamic "env" {
        for_each = local.mcp_settings

        content {
          name  = env.key
          value = env.value
        }
      }

      # /healthz answers without touching Dataverse.
      liveness_probe {
        transport = "HTTP"
        port      = var.port
        path      = "/healthz"
      }

      readiness_probe {
        transport = "HTTP"
        port      = var.port
        path      = "/healthz"
      }

      startup_probe {
        transport = "HTTP"
        port      = var.port
        path      = "/healthz"
      }
    }
  }

  lifecycle {
    precondition {
      condition     = var.auth_required_role != null || var.auth_required_scope != null
      error_message = "Set auth_required_role or auth_required_scope; the server refuses unrestricted access."
    }
  }
}
