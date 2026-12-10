// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using D365Tools.Runtime.Errors;
using Microsoft.Xrm.Sdk;

namespace D365Tools.Testing;

/// <summary>
/// Fluent builder for a <see cref="FakePluginExecutionContext"/>. Every option has a sensible default, so a test
/// only states what it cares about. Ids that are not set are fresh random values.
/// </summary>
public sealed class PluginContextBuilder
{
    private const string TargetKey = "Target";

    private readonly List<Action<FakePluginExecutionContext>> _steps = new List<Action<FakePluginExecutionContext>>();
    private Guid? _initiatingUserId;
    private int? _depth;
    private Guid? _correlationId;
    private IPluginExecutionContext? _parent;

    /// <summary>Sets the message name, for example the name of a create or update message.</summary>
    /// <param name="messageName">The message name.</param>
    /// <returns>This builder.</returns>
    public PluginContextBuilder Message(string messageName)
    {
        Guard.NotNull(messageName);
        return Apply(c => c.MessageName = messageName);
    }

    /// <summary>Sets the pipeline stage.</summary>
    /// <param name="stage">The stage.</param>
    /// <returns>This builder.</returns>
    public PluginContextBuilder Stage(PluginStage stage)
    {
        return Apply(c => c.Stage = (int)stage);
    }

    /// <summary>Sets synchronous or asynchronous execution.</summary>
    /// <param name="mode">The mode.</param>
    /// <returns>This builder.</returns>
    public PluginContextBuilder Mode(ExecutionMode mode)
    {
        return Apply(c => c.Mode = (int)mode);
    }

    /// <summary>Sets the table the message is about, by logical name.</summary>
    /// <param name="logicalName">The logical name of the table.</param>
    /// <returns>This builder.</returns>
    public PluginContextBuilder PrimaryEntityName(string logicalName)
    {
        Guard.NotNull(logicalName);
        return Apply(c => c.PrimaryEntityName = logicalName);
    }

    /// <summary>Sets the table the message is about from an early-bound entity type.</summary>
    /// <typeparam name="TEntity">The early-bound entity type.</typeparam>
    /// <returns>This builder.</returns>
    public PluginContextBuilder Entity<TEntity>()
        where TEntity : Entity, new()
    {
        return PrimaryEntityName(new TEntity().LogicalName);
    }

    /// <summary>Sets the secondary table of the message, for example the related table of an associate message.</summary>
    /// <param name="logicalName">The logical name of the table.</param>
    /// <returns>This builder.</returns>
    public PluginContextBuilder SecondaryEntityName(string logicalName)
    {
        Guard.NotNull(logicalName);
        return Apply(c => c.SecondaryEntityName = logicalName);
    }

    /// <summary>
    /// Sets the target row. Also sets the primary table name and id from the entity, so a typical create or
    /// update context needs nothing else.
    /// </summary>
    /// <param name="target">The target row.</param>
    /// <returns>This builder.</returns>
    public PluginContextBuilder Target(Entity target)
    {
        Guard.NotNull(target);
        return Apply(c =>
        {
            c.InputParameters[TargetKey] = target;
            c.PrimaryEntityName = target.LogicalName;
            c.PrimaryEntityId = target.Id;
        });
    }

    /// <summary>Sets the target as a reference, as the delete message does. Also sets the primary table name and id.</summary>
    /// <param name="target">The target reference.</param>
    /// <returns>This builder.</returns>
    public PluginContextBuilder Target(EntityReference target)
    {
        Guard.NotNull(target);
        return Apply(c =>
        {
            c.InputParameters[TargetKey] = target;
            c.PrimaryEntityName = target.LogicalName;
            c.PrimaryEntityId = target.Id;
        });
    }

    /// <summary>Adds or replaces an input parameter.</summary>
    /// <param name="name">The parameter name.</param>
    /// <param name="value">The value.</param>
    /// <returns>This builder.</returns>
    public PluginContextBuilder InputParameter(string name, object? value)
    {
        Guard.NotNull(name);
        return Apply(c => c.InputParameters[name] = value);
    }

    /// <summary>Adds or replaces an output parameter.</summary>
    /// <param name="name">The parameter name.</param>
    /// <param name="value">The value.</param>
    /// <returns>This builder.</returns>
    public PluginContextBuilder OutputParameter(string name, object? value)
    {
        Guard.NotNull(name);
        return Apply(c => c.OutputParameters[name] = value);
    }

    /// <summary>Adds or replaces a shared variable.</summary>
    /// <param name="name">The variable name.</param>
    /// <param name="value">The value.</param>
    /// <returns>This builder.</returns>
    public PluginContextBuilder SharedVariable(string name, object? value)
    {
        Guard.NotNull(name);
        return Apply(c => c.SharedVariables[name] = value);
    }

    /// <summary>Adds a pre-image under the name the step registered.</summary>
    /// <typeparam name="TEntity">The early-bound entity type of the image.</typeparam>
    /// <param name="name">The image name.</param>
    /// <param name="image">The image row.</param>
    /// <returns>This builder.</returns>
    public PluginContextBuilder PreImage<TEntity>(string name, TEntity image)
        where TEntity : Entity
    {
        Guard.NotNull(name);
        Guard.NotNull(image);
        return Apply(c => c.PreEntityImages[name] = image);
    }

    /// <summary>Adds a post-image under the name the step registered.</summary>
    /// <typeparam name="TEntity">The early-bound entity type of the image.</typeparam>
    /// <param name="name">The image name.</param>
    /// <param name="image">The image row.</param>
    /// <returns>This builder.</returns>
    public PluginContextBuilder PostImage<TEntity>(string name, TEntity image)
        where TEntity : Entity
    {
        Guard.NotNull(name);
        Guard.NotNull(image);
        return Apply(c => c.PostEntityImages[name] = image);
    }

    /// <summary>Sets the call depth. Without it the depth is 1, or the parent's depth plus one.</summary>
    /// <param name="depth">The depth.</param>
    /// <returns>This builder.</returns>
    public PluginContextBuilder Depth(int depth)
    {
        _depth = depth;
        return this;
    }

    /// <summary>Sets the user the plug-in runs as.</summary>
    /// <param name="userId">The user id.</param>
    /// <returns>This builder.</returns>
    public PluginContextBuilder UserId(Guid userId)
    {
        return Apply(c => c.UserId = userId);
    }

    /// <summary>Sets the user who started the operation. Without it this is the user id.</summary>
    /// <param name="userId">The user id.</param>
    /// <returns>This builder.</returns>
    public PluginContextBuilder InitiatingUserId(Guid userId)
    {
        _initiatingUserId = userId;
        return this;
    }

    /// <summary>Sets the business unit.</summary>
    /// <param name="businessUnitId">The business unit id.</param>
    /// <returns>This builder.</returns>
    public PluginContextBuilder BusinessUnitId(Guid businessUnitId)
    {
        return Apply(c => c.BusinessUnitId = businessUnitId);
    }

    /// <summary>Sets the organization (environment) id.</summary>
    /// <param name="organizationId">The organization id.</param>
    /// <returns>This builder.</returns>
    public PluginContextBuilder OrganizationId(Guid organizationId)
    {
        return Apply(c => c.OrganizationId = organizationId);
    }

    /// <summary>Sets the organization (environment) name.</summary>
    /// <param name="organizationName">The organization name.</param>
    /// <returns>This builder.</returns>
    public PluginContextBuilder OrganizationName(string organizationName)
    {
        Guard.NotNull(organizationName);
        return Apply(c => c.OrganizationName = organizationName);
    }

    /// <summary>Sets the correlation id. Without it a parent's correlation id is inherited.</summary>
    /// <param name="correlationId">The correlation id.</param>
    /// <returns>This builder.</returns>
    public PluginContextBuilder CorrelationId(Guid correlationId)
    {
        _correlationId = correlationId;
        return this;
    }

    /// <summary>Sets whether the step runs inside the database transaction.</summary>
    /// <param name="isInTransaction">True when inside the transaction.</param>
    /// <returns>This builder.</returns>
    public PluginContextBuilder IsInTransaction(bool isInTransaction = true)
    {
        return Apply(c => c.IsInTransaction = isInTransaction);
    }

    /// <summary>Sets the time the operation was created.</summary>
    /// <param name="createdOn">The time.</param>
    /// <returns>This builder.</returns>
    public PluginContextBuilder OperationCreatedOn(DateTime createdOn)
    {
        return Apply(c => c.OperationCreatedOn = createdOn);
    }

    /// <summary>Sets the parent context, as when a plug-in triggers another operation.</summary>
    /// <param name="parent">The parent context.</param>
    /// <returns>This builder.</returns>
    public PluginContextBuilder ParentContext(IPluginExecutionContext parent)
    {
        _parent = Guard.NotNull(parent);
        return this;
    }

    /// <summary>Sets the parent context from a nested builder. Chain this for deeper parent chains.</summary>
    /// <param name="configure">Configures the parent.</param>
    /// <returns>This builder.</returns>
    public PluginContextBuilder ParentContext(Action<PluginContextBuilder> configure)
    {
        Guard.NotNull(configure);
        var parent = new PluginContextBuilder();
        configure(parent);
        return ParentContext(parent.Build());
    }

    /// <summary>Applies any other change to the context, for values this builder has no option for.</summary>
    /// <param name="configure">Changes the context.</param>
    /// <returns>This builder.</returns>
    public PluginContextBuilder Configure(Action<FakePluginExecutionContext> configure)
    {
        Guard.NotNull(configure);
        return Apply(configure);
    }

    /// <summary>Creates the context. Each call returns a new, independent context built from the stated options.</summary>
    /// <returns>The execution context.</returns>
    public FakePluginExecutionContext Build()
    {
        var context = NewContextWithDefaults();
        foreach (var step in _steps)
        {
            step(context);
        }

        context.ParentContext = _parent;
        context.InitiatingUserId = _initiatingUserId ?? context.UserId;
        ApplyParentDefaults(context);
        return context;
    }

    private static FakePluginExecutionContext NewContextWithDefaults()
    {
        return new FakePluginExecutionContext
        {
            Stage = (int)PluginStage.PostOperation,
            UserId = Guid.NewGuid(),
            BusinessUnitId = Guid.NewGuid(),
            OrganizationId = Guid.NewGuid(),
            CorrelationId = Guid.NewGuid(),
            OperationId = Guid.NewGuid(),
            RequestId = Guid.NewGuid(),
            OperationCreatedOn = DateTime.UtcNow,
        };
    }

    private void ApplyParentDefaults(FakePluginExecutionContext context)
    {
        context.Depth = _depth ?? (_parent?.Depth + 1) ?? 1;
        context.CorrelationId = _correlationId ?? _parent?.CorrelationId ?? context.CorrelationId;
    }

    private PluginContextBuilder Apply(Action<FakePluginExecutionContext> step)
    {
        _steps.Add(step);
        return this;
    }
}
