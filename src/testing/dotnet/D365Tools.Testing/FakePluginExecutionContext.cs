// SPDX-License-Identifier: MIT

using System;
using Microsoft.Xrm.Sdk;

namespace D365Tools.Testing;

/// <summary>
/// A plain, fully settable implementation of the plug-in execution context. Create it with
/// <see cref="PluginContextBuilder"/>; the properties stay writable so a test can adjust a value afterwards.
/// </summary>
public sealed class FakePluginExecutionContext : IPluginExecutionContext7
{
    /// <inheritdoc />
    public Guid BusinessUnitId { get; set; }

    /// <inheritdoc />
    public Guid CorrelationId { get; set; }

    /// <inheritdoc />
    public int Depth { get; set; }

    /// <inheritdoc />
    public Guid InitiatingUserId { get; set; }

    /// <inheritdoc />
    public ParameterCollection InputParameters { get; } = new ParameterCollection();

    /// <inheritdoc />
    public bool IsExecutingOffline { get; set; }

    /// <inheritdoc />
    public bool IsInTransaction { get; set; }

    /// <inheritdoc />
    public bool IsOfflinePlayback { get; set; }

    /// <inheritdoc />
    public int IsolationMode { get; set; }

    /// <inheritdoc />
    public string MessageName { get; set; } = string.Empty;

    /// <inheritdoc />
    public int Mode { get; set; }

    /// <inheritdoc />
    public DateTime OperationCreatedOn { get; set; }

    /// <inheritdoc />
    public Guid OperationId { get; set; }

    /// <inheritdoc />
    public Guid OrganizationId { get; set; }

    /// <inheritdoc />
    public string OrganizationName { get; set; } = string.Empty;

    /// <inheritdoc />
    public ParameterCollection OutputParameters { get; } = new ParameterCollection();

    /// <inheritdoc />
    public EntityReference OwningExtension { get; set; } = new EntityReference();

    /// <inheritdoc />
    public EntityImageCollection PostEntityImages { get; } = new EntityImageCollection();

    /// <inheritdoc />
    public EntityImageCollection PreEntityImages { get; } = new EntityImageCollection();

    /// <inheritdoc />
    public Guid PrimaryEntityId { get; set; }

    /// <inheritdoc />
    public string PrimaryEntityName { get; set; } = string.Empty;

    /// <inheritdoc />
    public Guid? RequestId { get; set; }

    /// <inheritdoc />
    public string SecondaryEntityName { get; set; } = string.Empty;

    /// <inheritdoc />
    public ParameterCollection SharedVariables { get; } = new ParameterCollection();

    /// <inheritdoc />
    public Guid UserId { get; set; }

    /// <inheritdoc />
    public IPluginExecutionContext? ParentContext { get; set; }

    /// <inheritdoc />
    public int Stage { get; set; }

    /// <inheritdoc />
    public Guid InitiatingUserApplicationId { get; set; }

    /// <inheritdoc />
    public Guid InitiatingUserAzureActiveDirectoryObjectId { get; set; }

    /// <inheritdoc />
    public bool IsPortalsClientCall { get; set; }

    /// <inheritdoc />
    public Guid PortalsContactId { get; set; }

    /// <inheritdoc />
    public Guid UserAzureActiveDirectoryObjectId { get; set; }

    /// <inheritdoc />
    public Guid AuthenticatedUserId { get; set; }

    /// <inheritdoc />
    public EntityImageCollection[] PostEntityImagesCollection => new[] { PostEntityImages };

    /// <inheritdoc />
    public EntityImageCollection[] PreEntityImagesCollection => new[] { PreEntityImages };

    /// <inheritdoc />
    public string InitiatingUserAgent { get; set; } = string.Empty;

    /// <inheritdoc />
    public string EnvironmentId { get; set; } = string.Empty;

    /// <inheritdoc />
    public Guid TenantId { get; set; }

    /// <inheritdoc />
    public bool IsApplicationUser { get; set; }
}
