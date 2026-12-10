// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.IO;
using System.Linq;
using D365Tools.Registration;
using Microsoft.Xrm.Sdk;

namespace D365Tools.Alm.Tests.TestSupport;

/// <summary>Manifests and matching Dataverse rows for the plug-in push tests. The assembly is D365Tools.Alm itself.</summary>
internal static class Registrations
{
    public const string AssemblyName = "D365Tools.Alm";

    public static readonly Guid AssemblyId = Guid.Parse("10000000-0000-0000-0000-000000000000");
    public static readonly Guid TypeId = Guid.Parse("20000000-0000-0000-0000-000000000000");
    public static readonly Guid CreateStepId = Guid.Parse("30000000-0000-0000-0000-000000000001");
    public static readonly Guid UpdateStepId = Guid.Parse("30000000-0000-0000-0000-000000000002");
    public static readonly Guid ImageId = Guid.Parse("40000000-0000-0000-0000-000000000001");
    public static readonly Guid CreateMessageId = Guid.Parse("50000000-0000-0000-0000-000000000001");
    public static readonly Guid UpdateMessageId = Guid.Parse("50000000-0000-0000-0000-000000000002");
    public static readonly Guid CreateFilterId = Guid.Parse("60000000-0000-0000-0000-000000000001");
    public static readonly Guid UpdateFilterId = Guid.Parse("60000000-0000-0000-0000-000000000002");

    public static string AssemblyPath => typeof(AlmService).Assembly.Location;

    public static byte[] Content => File.ReadAllBytes(AssemblyPath);

    public static ImageEntry Image() => new(ImageId, "PreImage", "PreImage", "pre", "Target", ["name", "accountnumber"]);

    public static StepEntry CreateStep() =>
        new(CreateStepId, "Account: create", "Creates.", "Create", "account", "postOperation", "asynchronous", 5, null, true, "callingUser", null, null, []);

    public static StepEntry UpdateStep() =>
        new(UpdateStepId, "Account: update", null, "Update", "account", "preOperation", "synchronous", 1, ["name", "accountnumber"], false, "callingUser", null, null, [Image()]);

    public static PluginManifest Manifest(params StepEntry[] steps) =>
        new(
            PluginManifest.CurrentFormatVersion,
            new AssemblyEntry(AssemblyId, AssemblyName, "1.0.0.0", "neutral", null),
            [new PluginTypeEntry(TypeId, "Acme.Plugins.AccountPlugin", steps.Length == 0 ? [CreateStep(), UpdateStep()] : steps)],
            []);

    public static string Write(TempDir dir, PluginManifest manifest) => dir.Write("registration.json", ManifestJson.Serialize(manifest));

    public static Entity AssemblyRow(byte[]? content = null, string version = "1.0.0.0") =>
        new("pluginassembly", AssemblyId)
        {
            ["name"] = AssemblyName,
            ["version"] = version,
            ["culture"] = "neutral",
            ["publickeytoken"] = string.Empty,
            ["content"] = Convert.ToBase64String(content ?? Content),
        };

    public static Entity TypeRow(Guid? id = null) => new("plugintype", id ?? TypeId) { ["typename"] = "Acme.Plugins.AccountPlugin" };

    public static Entity StepRow(StepEntry step, Guid? typeId = null, string? table = null, int? rank = null)
    {
        var row = new Entity("sdkmessageprocessingstep", step.Id)
        {
            ["name"] = step.Name,
            ["description"] = step.Description ?? string.Empty,
            ["stage"] = new OptionSetValue(Stage(step.Stage)),
            ["mode"] = new OptionSetValue(step.Mode == "asynchronous" ? 1 : 0),
            ["rank"] = rank ?? step.ExecutionOrder,
            ["filteringattributes"] = Columns(step.FilteringAttributes),
            ["asyncautodelete"] = step.AsyncAutoDelete,
            ["plugintypeid"] = new EntityReference("plugintype", typeId ?? TypeId),
            ["message.name"] = new AliasedValue("sdkmessage", "name", step.Message),
        };
        if ((table ?? step.Table) is { } primary)
        {
            row["filter.primaryobjecttypecode"] = new AliasedValue("sdkmessagefilter", "primaryobjecttypecode", primary);
        }

        return row;
    }

    private static int Stage(string stage) => stage == "postOperation" ? 40 : 20;

    private static string? Columns(System.Collections.Generic.IReadOnlyList<string>? columns) => columns is null ? null : string.Join(",", columns);

    public static Entity ImageRow(ImageEntry image, Guid stepId, Guid? id = null) =>
        new("sdkmessageprocessingstepimage", id ?? image.Id)
        {
            ["name"] = image.Name,
            ["entityalias"] = image.EntityAlias,
            ["imagetype"] = new OptionSetValue(image.Type == "pre" ? 0 : 1),
            ["messagepropertyname"] = image.MessagePropertyName,
            ["attributes"] = string.Join(",", image.Attributes),
            ["sdkmessageprocessingstepid"] = new EntityReference("sdkmessageprocessingstep", stepId),
        };

    public static void AnswerMessages(Microsoft.PowerPlatform.Dataverse.Client.IOrganizationServiceAsync2 service)
    {
        service.Answer("sdkmessage", new Entity("sdkmessage", CreateMessageId) { ["name"] = "Create" }, new Entity("sdkmessage", UpdateMessageId) { ["name"] = "update" });
        service.Answer(
            "sdkmessagefilter",
            new Entity("sdkmessagefilter", CreateFilterId) { ["sdkmessageid"] = new EntityReference("sdkmessage", CreateMessageId), ["primaryobjecttypecode"] = "account" },
            new Entity("sdkmessagefilter", UpdateFilterId) { ["sdkmessageid"] = new EntityReference("sdkmessage", UpdateMessageId), ["primaryobjecttypecode"] = "account" });
    }

    public static string[] Lines(System.Collections.Generic.IReadOnlyList<Push.PlanItem> plan) => plan.Select(item => item.ToString()).ToArray();
}
