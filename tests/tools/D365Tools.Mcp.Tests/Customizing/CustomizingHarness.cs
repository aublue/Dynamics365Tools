// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using D365Tools.Connection.Profiles;
using D365Tools.Mcp.Configuration;
using D365Tools.Mcp.Server;
using D365Tools.Mcp.Tests.TestSupport;
using D365Tools.Mcp.Writes;
using Microsoft.Crm.Sdk.Messages;
using Microsoft.PowerPlatform.Dataverse.Client;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Messages;
using Microsoft.Xrm.Sdk.Metadata;
using Microsoft.Xrm.Sdk.Query;
using ModelContextProtocol.Protocol;
using NSubstitute;

namespace D365Tools.Mcp.Tests.Customizing;

/// <summary>A dispatcher with the customizing toolset over a substituted service that answers the customizing requests.</summary>
internal sealed class CustomizingHarness
{
    public const string Ribbon =
        """
        <RibbonDiffXml>
          <CustomActions>
            <CustomAction Id="acme.hello.CustomAction" Location="Mscrm.Form.account.MainTab.Save.Controls._children">
              <CommandUIDefinition><Button Id="acme.hello.Button" Command="acme.hello.Command" Image16by16="$webresource:acme_/icon.svg" /></CommandUIDefinition>
            </CustomAction>
          </CustomActions>
          <Templates><RibbonTemplates Id="Mscrm.Templates" /></Templates>
          <CommandDefinitions>
            <CommandDefinition Id="acme.hello.Command">
              <EnableRules><EnableRule Id="Mscrm.Enabled" /></EnableRules>
              <DisplayRules />
              <Actions><JavaScriptFunction FunctionName="hello" Library="$webresource:acme_/hello.js" /></Actions>
            </CommandDefinition>
          </CommandDefinitions>
          <RuleDefinitions><TabDisplayRules /><DisplayRules /><EnableRules /></RuleDefinitions>
          <LocLabels />
        </RibbonDiffXml>
        """;

    private const string Customizations =
        """
        <ImportExportXml>
          <Entities>
            <Entity>
              <Name>Account</Name>
              <EntityInfo><entity Name="Account"><attributes>
                <attribute PhysicalName="IndustryCode"><LogicalName>industrycode</LogicalName><optionset Name="account_industrycode"><options><option value="1" /><option value="2" /></options></optionset></attribute>
                <attribute PhysicalName="Name"><LogicalName>name</LogicalName></attribute>
              </attributes></entity></EntityInfo>
              <FormXml />
              <RibbonDiffXml><CustomActions /><Templates /><CommandDefinitions /><RuleDefinitions /><LocLabels /></RibbonDiffXml>
            </Entity>
          </Entities>
          <optionsets><optionset Name="acme_priority"><options><option value="100000000" /></options></optionset></optionsets>
          <Languages><Language>1033</Language></Languages>
        </ImportExportXml>
        """;

    private const string Solution =
        """<ImportExportXml><SolutionManifest><UniqueName>AcmeDev</UniqueName><RootComponents><RootComponent type="1" schemaName="account" behavior="0" /><RootComponent type="9" schemaName="acme_priority" behavior="0" /></RootComponents></SolutionManifest></ImportExportXml>""";

    public CustomizingHarness(EnvironmentType type = EnvironmentType.Dev, bool allowWrite = true, int budget = McpSettings.DefaultResponseBudget, string customizations = Customizations)
    {
        Settings = Fixtures.Settings(budget: budget) with { AllowWrite = allowWrite, Toolsets = new HashSet<Toolset> { Toolset.Customizing } };
        Dispatcher = Fixtures.Dispatcher(Service, Settings, Audit, connection: Fixtures.Connection(Service, type, canWrite: allowWrite), writes: Fixtures.Writes(Settings));
        Service.ExecuteAsync(Arg.Any<OrganizationRequest>(), Arg.Any<CancellationToken>()).Returns(call => Answer(call.Arg<OrganizationRequest>()));
        Service.RetrieveMultipleAsync(Arg.Any<QueryBase>(), Arg.Any<CancellationToken>()).Returns(call =>
        {
            Queries.Add(call.Arg<QueryBase>());
            return Task.FromResult(new EntityCollection([.. WebResources.Select(name => new Entity("webresource") { ["name"] = name })]));
        });
        Exported = Zip("solution.xml", Solution, "customizations.xml", customizations, "[Content_Types].xml", "<Types />");
    }

    public IOrganizationServiceAsync2 Service { get; } = Fixtures.Service();

    public RecordingAuditSink Audit { get; } = new();

    public McpSettings Settings { get; }

    public ToolDispatcher Dispatcher { get; }

    public List<OrganizationRequest> Requests { get; } = [];

    public List<QueryBase> Queries { get; } = [];

    public List<string> WebResources { get; } = ["acme_/hello.js", "acme_/icon.svg"];

    public AttributeMetadata Attribute { get; set; } = Choice();

    public OptionSetMetadata Global { get; set; } = GlobalChoice();

    public byte[] Exported { get; set; }

    public string MergedRibbon { get; set; } = "<RibbonDiffXml><CommandDefinitions><CommandDefinition Id=\"Mscrm.SavePrimary\" /></CommandDefinitions><RuleDefinitions><EnableRules><EnableRule Id=\"Mscrm.Enabled\" /></EnableRules></RuleDefinitions></RibbonDiffXml>";

    public IEnumerable<string> RequestNames => Requests.Select(request => request.RequestName);

    public static Label Label(params (string Text, int Language)[] labels)
    {
        var label = new Label();
        foreach (var (text, language) in labels)
        {
            label.LocalizedLabels.Add(new LocalizedLabel(text, language));
        }

        // As Dataverse returns it for a user with language 1033.
        label.UserLocalizedLabel = label.LocalizedLabels.FirstOrDefault(localized => localized.LanguageCode == 1033);

        return label;
    }

    public static PicklistAttributeMetadata Choice() => new()
    {
        LogicalName = "industrycode",
        DisplayName = Label(("Industry", 1033), ("Branche", 1031)),
        Description = Label(("Kind of business", 1033)),
        OptionSet = new OptionSetMetadata(new OptionMetadataCollection(new List<OptionMetadata>
        {
            new(Label(("Retail", 1033), ("Handel", 1031)), 1) { Description = Label(("Shops", 1033)), ExternalValue = "R" },
            new(Label(("Services", 1033)), 2),
        })) { IsGlobal = false, Name = "account_industrycode" },
    };

    public static OptionSetMetadata GlobalChoice() =>
        new(new OptionMetadataCollection(new List<OptionMetadata> { new(Label(("Low", 1033)), 100000000) })) { IsGlobal = true, Name = "acme_priority" };

    public static byte[] Zip(params string[] nameAndContent)
    {
        using var stream = new MemoryStream();
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            for (var index = 0; index < nameAndContent.Length; index += 2)
            {
                using var entry = archive.CreateEntry(nameAndContent[index]).Open();
                entry.Write(Encoding.UTF8.GetBytes(nameAndContent[index + 1]));
            }
        }

        return stream.ToArray();
    }

    public static string Part(byte[] zip, string name)
    {
        using var archive = new ZipArchive(new MemoryStream(zip), ZipArchiveMode.Read);
        using var reader = new StreamReader(archive.GetEntry(name)!.Open());
        return reader.ReadToEnd();
    }

    public async Task<CallToolResult> Call(string tool, string json, IConfirmationChannel? channel = null) =>
        await Dispatcher.CallAsync(tool, Fixtures.Args(json), channel ?? NoConfirmationChannel.Instance, CancellationToken.None);

    public async Task<CallToolResult> PreviewAndConfirm(string tool, string json)
    {
        var preview = Fixtures.Json(await Call(tool, json));
        var token = preview["confirmationToken"]!.GetValue<string>();
        Requests.Clear();
        return await Call(tool, json[..^1] + ",\"confirmationToken\":\"" + token + "\"}");
    }

    public T Single<T>()
        where T : OrganizationRequest => Requests.OfType<T>().Single();

    private Task<OrganizationResponse> Answer(OrganizationRequest request)
    {
        Requests.Add(request);
        OrganizationResponse response = request switch
        {
            RetrieveAttributeRequest => new RetrieveAttributeResponse { Results = { ["AttributeMetadata"] = Attribute } },
            RetrieveOptionSetRequest => new RetrieveOptionSetResponse { Results = { ["OptionSetMetadata"] = Global } },
            RetrieveProvisionedLanguagesRequest => new RetrieveProvisionedLanguagesResponse { Results = { ["RetrieveProvisionedLanguages"] = new[] { 1033, 1031 } } },
            RetrieveEntityRibbonRequest => new RetrieveEntityRibbonResponse { Results = { ["CompressedEntityXml"] = Zip("RibbonXml.xml", MergedRibbon) } },
            ExportSolutionRequest => new ExportSolutionResponse { Results = { ["ExportSolutionFile"] = Exported } },
            _ => new OrganizationResponse(),
        };
        return Task.FromResult(response);
    }
}
