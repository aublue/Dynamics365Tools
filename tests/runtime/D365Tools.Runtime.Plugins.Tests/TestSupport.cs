// SPDX-License-Identifier: MIT

using System;
using Acme.Model;
using D365Tools.Runtime.Errors;
using D365Tools.Testing;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Microsoft.Xrm.Sdk;
using TestStage = D365Tools.Testing.PluginStage;

namespace D365Tools.Runtime.Plugins.Tests;

/// <summary>Image names of the account steps, as a project defines them centrally.</summary>
internal static class AccountImages
{
    public const string PreImage = PluginImages.PreImage;

    public const string Full = "Full";
}

internal static class Contexts
{
    /// <summary>A synchronous pre-operation update of an account with a pre-image under the default name.</summary>
    public static PluginContextBuilder AccountUpdate(Account? target = null)
    {
        var row = target ?? new Account { Id = Guid.NewGuid(), Name = "New name" };
        return new PluginContextBuilder()
            .Message(PluginMessage.Update)
            .Stage(TestStage.PreOperation)
            .Mode(ExecutionMode.Synchronous)
            .Target(row)
            .PreImage(PluginImages.PreImage, new Account { Id = row.Id, Name = "Old name", AccountNumber = "A-1" });
    }
}

internal static class Errors
{
    /// <summary>Runs the action and returns the keyed exception it throws.</summary>
    public static D365Exception Capture(Action action)
    {
        return Assert.ThrowsExactly<D365Exception>(action);
    }

    /// <summary>Returns the value of a placeholder argument of an error.</summary>
    public static object? Argument(D365Exception exception, string name)
    {
        Assert.IsTrue(exception.Error.Arguments.TryGetValue(name, out var value), "argument " + name);
        return value;
    }
}

/// <summary>Collects the services of a fake provider for direct use of <see cref="PluginExecution"/>.</summary>
internal static class Executions
{
    public static PluginExecution Create(FakeServiceProvider provider, PluginServices? services = null)
    {
        return new PluginExecution(provider, services ?? new PluginServices());
    }

    public static PluginExecution Create(IPluginExecutionContext7 context, IOrganizationService? service = null)
    {
        return Create(new FakeServiceProvider(context, service));
    }
}
