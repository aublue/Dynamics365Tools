// SPDX-License-Identifier: MIT

using System;
using Acme.Model;
using D365Tools.Runtime.Plugins;
using TestStage = D365Tools.Testing.PluginStage;
using D365Tools.Testing;
using D365Tools.Testing.Data;
using Microsoft.Xrm.Sdk;

namespace Acme.Plugins.Tests;

/// <summary>Builds the contexts and services that the plug-in tests share.</summary>
internal static class Support
{
    public const int German = 1031;

    public static readonly Guid User = Guid.Parse("00000000-0000-0000-0000-0000000000a1");

    /// <summary>An in-memory service whose user (the initiating user of the contexts below) reads the given UI language.</summary>
    public static InMemoryOrganizationService ServiceWithLanguage(int? languageId)
    {
        var service = new InMemoryOrganizationService();
        var settings = new Entity("usersettings", User);
        if (languageId is not null)
        {
            settings["uilanguageid"] = languageId.Value;
        }

        service.Seed(settings);
        return service;
    }

    public static PluginContextBuilder Account(string message, Account target)
    {
        return new PluginContextBuilder()
            .Message(message)
            .Stage(TestStage.PreOperation)
            .UserId(User)
            .Target(target);
    }

    public static PluginContextBuilder ScoreRequest(EntityReference? account, decimal? weight)
    {
        var builder = new PluginContextBuilder()
            .Message(Acme_CalculateScoreRequest.MessageName)
            .Configure(c => c.Stage = (int)D365Tools.Runtime.Plugins.PluginStage.MainOperation)
            .UserId(User);
        if (account is not null)
        {
            builder.InputParameter(Acme_CalculateScoreRequest.ParameterNames.Account, account);
        }

        return weight is null ? builder : builder.InputParameter(Acme_CalculateScoreRequest.ParameterNames.Weight, weight.Value);
    }
}
