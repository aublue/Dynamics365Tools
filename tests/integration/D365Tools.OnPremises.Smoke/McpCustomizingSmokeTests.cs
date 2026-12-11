// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using D365Tools.Connection.Authentication;
using D365Tools.Connection.Dataverse;
using D365Tools.Connection.Platform;
using D365Tools.Connection.Profiles;
using D365Tools.Connection.Secrets;
using D365Tools.Mcp.Configuration;
using D365Tools.Mcp.Metadata;
using D365Tools.Mcp.Safeguards;
using D365Tools.Mcp.Server;
using D365Tools.Mcp.Writes;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.PowerPlatform.Dataverse.Client;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Messages;
using Microsoft.Xrm.Sdk.Metadata;
using Microsoft.Xrm.Sdk.Query;
using ModelContextProtocol.Protocol;

namespace D365Tools.OnPremises.Smoke;

/// <summary>
/// The customizing tools of the MCP server (ADR 0054) against a live on-premises Dev organization, through the tool
/// dispatcher with the token confirmation flow. They need a throwaway unmanaged solution <see cref="SolutionName"/>
/// with a user-owned table <see cref="Table"/>, a local choice column <see cref="LocalChoice"/> and a column
/// <see cref="GlobalColumn"/> using the global choice <see cref="GlobalChoice"/> (both with the options
/// <see cref="FirstOption"/> and <see cref="FirstOption"/> + 1), and a web resource <see cref="WebResource"/>;
/// they are inconclusive when these are missing. Every test restores what it changed.
/// </summary>
[TestClass]
public sealed class McpCustomizingSmokeTests
{
    private const string SolutionName = "D365ToolsM5";
    private const string Table = "dtm5_ribbontest";
    private const string LocalChoice = "dtm5_size";
    private const string GlobalColumn = "dtm5_color";
    private const string GlobalChoice = "dtm5_globalcolor";
    private const string WebResource = "dtm5_/hello.js";
    private const int FirstOption = 723460000;
    private const int German = 1031;

    private static DataverseConnection? _connection;
    private static ToolDispatcher _dispatcher = null!;

    public TestContext TestContext { get; set; } = null!;

    private CancellationToken Token => TestContext.CancellationToken;

    [ClassInitialize]
    public static async Task ConnectAsync(TestContext context)
    {
        var environment = new ProcessEnvironmentVariables();
        var url = environment.Read("D365T_LIVE_URL");
        var user = environment.Read("D365T_LIVE_USER");
        if (string.IsNullOrEmpty(url) || string.IsNullOrEmpty(user) || string.IsNullOrEmpty(environment.Read("D365T_LIVE_PASSWORD")))
        {
            return;
        }

        var profile = new ConnectionProfile
        {
            Name = "live",
            EnvironmentUrl = new Uri(url),
            EnvironmentType = EnvironmentType.Dev,
            Authentication = new AuthenticationSettings { Kind = AuthenticationKind.Windows, Username = user, SecretReference = "env:D365T_LIVE_PASSWORD" },
        };
        var secrets = new SecretResolver([new EnvironmentSecretSource(environment)]);
        var factory = new DataverseConnectionFactory(new TokenProviderFactory([]), new ServiceClientBuilder(NullLogger.Instance), [new WindowsServiceConnector(secrets)]);
        _connection = await factory.ConnectAsync(profile, new ConnectionRequest(Write: true), context.CancellationToken);
        if (!await ArtifactsExistAsync(_connection.Service, context.CancellationToken))
        {
            _connection = null;
            return;
        }

        var settings = new McpSettings
        {
            ProfileName = "live",
            AllowWrite = true,
            Toolsets = new HashSet<Toolset> { Toolset.Customizing },
            ResponseBudget = McpSettings.MaxResponseBudget,
        };
        _dispatcher = new ToolDispatcher(
            DataverseMcpServer.AllTools(),
            _connection,
            settings,
            MetadataSetup.Create(settings, profile, null, TimeProvider.System),
            new NullAuditSink(),
            NullLogger.Instance,
            TimeProvider.System,
            new WriteSession(settings, url, TimeProvider.System));
    }

    [ClassCleanup]
    public static void Disconnect() => _connection?.Dispose();

    [TestInitialize]
    public void RequireEnvironment()
    {
        if (_connection is null)
        {
            Assert.Inconclusive("Set D365T_LIVE_URL, D365T_LIVE_USER and D365T_LIVE_PASSWORD and create the throwaway customizations named in this class.");
        }
    }

    [TestMethod]
    public async Task Ribbon_ExportImportRoundTrip_KeepsColumnsFormsAndViews()
    {
        var original = (await CallAsync("ribbon_export", new { table = Table, solution = SolutionName, includeMergedCommands = true }))["ribbonDiffXml"]!.GetValue<string>();
        var before = await ShapeAsync();
        var ribbon = Ribbon("d365t.smoke.hello");
        try
        {
            var preview = await PreviewAsync("ribbon_import", new { table = Table, solution = SolutionName, ribbonDiffXml = ribbon });
            Assert.AreEqual(1, preview["preview"]!["customActions"]!.GetValue<int>());
            await ConfirmAsync("ribbon_import", new { table = Table, solution = SolutionName, ribbonDiffXml = ribbon }, preview);

            var exported = (await CallAsync("ribbon_export", new { table = Table, solution = SolutionName }))["ribbonDiffXml"]!.GetValue<string>();
            StringAssert.Contains(exported, "d365t.smoke.hello.Button");
            Assert.AreEqual(before, await ShapeAsync());

            var broken = await _dispatcher.CallAsync("ribbon_import", Args(new { table = Table, solution = SolutionName, ribbonDiffXml = ribbon.Replace(WebResource, "dtm5_/missing.js", StringComparison.Ordinal) }), Token);
            Assert.AreEqual("customizing.ribbon.webResourceUnknown", Error(broken));
        }
        finally
        {
            var restore = new { table = Table, solution = SolutionName, ribbonDiffXml = original };
            await ConfirmAsync("ribbon_import", restore, await PreviewAsync("ribbon_import", restore));
        }

        var restored = (await CallAsync("ribbon_export", new { table = Table, solution = SolutionName }))["ribbonDiffXml"]!.GetValue<string>();
        Assert.IsFalse(restored.Contains("d365t.smoke.hello", StringComparison.Ordinal));
        Assert.AreEqual(before, await ShapeAsync());
    }

    [TestMethod]
    public async Task Labels_SetGermanTexts_ThenRestore()
    {
        var before = await CallAsync("describe_labels", new { table = Table, column = LocalChoice });
        CollectionAssert.Contains(before["languages"]!.AsArray().Select(code => code!.GetValue<int>()).ToArray(), German);
        var oldName = (string?)before["displayName"]![German.ToString(System.Globalization.CultureInfo.InvariantCulture)];
        var oldOption = (string?)before["options"]![0]!["label"]![German.ToString(System.Globalization.CultureInfo.InvariantCulture)];
        var change = new
        {
            table = Table,
            column = LocalChoice,
            displayName = new Dictionary<string, string> { ["1031"] = "Größe (Smoke)" },
            options = new[] { new { value = FirstOption, label = new Dictionary<string, string> { ["1031"] = "Klein (Smoke)" } } },
        };
        try
        {
            await ConfirmAsync("set_labels", change, await PreviewAsync("set_labels", change));
            var after = await CallAsync("describe_labels", new { table = Table, column = LocalChoice });
            Assert.AreEqual("Größe (Smoke)", (string?)after["displayName"]!["1031"]);
            Assert.AreEqual((string?)before["displayName"]!["1033"], (string?)after["displayName"]!["1033"]);
            Assert.AreEqual("Klein (Smoke)", (string?)after["options"]![0]!["label"]!["1031"]);

            var unknown = await _dispatcher.CallAsync("set_labels", Args(new { table = Table, column = LocalChoice, displayName = new Dictionary<string, string> { ["1036"] = "x" } }), Token);
            Assert.AreEqual("mcp.customizing.languageNotProvisioned", Error(unknown));
        }
        finally
        {
            var restore = new
            {
                table = Table,
                column = LocalChoice,
                displayName = new Dictionary<string, string> { ["1031"] = oldName ?? "Size" },
                options = new[] { new { value = FirstOption, label = new Dictionary<string, string> { ["1031"] = oldOption ?? "Small" } } },
            };
            await ConfirmAsync("set_labels", restore, await PreviewAsync("set_labels", restore));
        }
    }

    [TestMethod]
    public async Task ExternalValues_LocalAndGlobalChoices_ThenClear()
    {
        var local = new { table = Table, column = LocalChoice, solution = SolutionName, values = new[] { new { value = FirstOption, externalValue = "S-smoke" }, new { value = FirstOption + 1, externalValue = "L-smoke" } } };
        var global = new { optionSet = GlobalChoice, solution = SolutionName, values = new[] { new { value = FirstOption, externalValue = "R-smoke" } } };
        try
        {
            await ConfirmAsync("set_external_values", local, await PreviewAsync("set_external_values", local));
            await ConfirmAsync("set_external_values", global, await PreviewAsync("set_external_values", global));

            var localOptions = (await CallAsync("describe_labels", new { table = Table, column = LocalChoice }))["options"]!.AsArray();
            CollectionAssert.AreEqual(new[] { "S-smoke", "L-smoke" }, localOptions.Select(option => (string?)option!["externalValue"]).ToArray());
            var globalOptions = (await CallAsync("describe_labels", new { optionSet = GlobalChoice }))["options"]!.AsArray();
            Assert.AreEqual("R-smoke", (string?)globalOptions[0]!["externalValue"]);
            var viaColumn = (await CallAsync("describe_labels", new { table = Table, column = GlobalColumn }))["optionSet"];
            Assert.AreEqual(GlobalChoice, (string?)viaColumn);
        }
        finally
        {
            var clearLocal = local with { values = [new { value = FirstOption, externalValue = string.Empty }, new { value = FirstOption + 1, externalValue = string.Empty }] };
            var clearGlobal = global with { values = [new { value = FirstOption, externalValue = string.Empty }] };
            await ConfirmAsync("set_external_values", clearLocal, await PreviewAsync("set_external_values", clearLocal));
            await ConfirmAsync("set_external_values", clearGlobal, await PreviewAsync("set_external_values", clearGlobal));
        }

        var cleared = (await CallAsync("describe_labels", new { table = Table, column = LocalChoice }))["options"]!.AsArray();
        Assert.IsTrue(cleared.All(option => option!["externalValue"] is null));
    }

    private static string Ribbon(string id) =>
        $$"""
        <RibbonDiffXml>
          <CustomActions>
            <CustomAction Id="{{id}}.CustomAction" Location="Mscrm.Form.{{Table}}.MainTab.Save.Controls._children" Sequence="900">
              <CommandUIDefinition>
                <Button Id="{{id}}.Button" Command="{{id}}.Command" LabelText="$LocLabels:{{id}}.Label" Sequence="900" TemplateAlias="o1" />
              </CommandUIDefinition>
            </CustomAction>
          </CustomActions>
          <Templates>
            <RibbonTemplates Id="Mscrm.Templates"></RibbonTemplates>
          </Templates>
          <CommandDefinitions>
            <CommandDefinition Id="{{id}}.Command">
              <EnableRules />
              <DisplayRules />
              <Actions>
                <JavaScriptFunction FunctionName="isNaN" Library="$webresource:{{WebResource}}" />
              </Actions>
            </CommandDefinition>
          </CommandDefinitions>
          <RuleDefinitions>
            <TabDisplayRules />
            <DisplayRules />
            <EnableRules />
          </RuleDefinitions>
          <LocLabels>
            <LocLabel Id="{{id}}.Label">
              <Titles>
                <Title description="Hello" languagecode="1033" />
                <Title description="Hallo" languagecode="1031" />
              </Titles>
            </LocLabel>
          </LocLabels>
        </RibbonDiffXml>
        """;

    private static async Task<bool> ArtifactsExistAsync(IOrganizationServiceAsync2 service, CancellationToken cancellationToken)
    {
        var query = new QueryExpression("solution") { ColumnSet = new ColumnSet("uniquename"), TopCount = 1 };
        query.Criteria.AddCondition("uniquename", ConditionOperator.Equal, SolutionName);
        return (await service.RetrieveMultipleAsync(query, cancellationToken)).Entities.Count == 1;
    }

    private async Task<string> ShapeAsync()
    {
        var entity = (RetrieveEntityResponse)await _connection!.Service.ExecuteAsync(new RetrieveEntityRequest { LogicalName = Table, EntityFilters = EntityFilters.Attributes }, Token);
        var forms = new QueryExpression("systemform") { ColumnSet = new ColumnSet("formid") };
        forms.Criteria.AddCondition("objecttypecode", ConditionOperator.Equal, entity.EntityMetadata.ObjectTypeCode!.Value);
        var views = new QueryExpression("savedquery") { ColumnSet = new ColumnSet("savedqueryid") };
        views.Criteria.AddCondition("returnedtypecode", ConditionOperator.Equal, entity.EntityMetadata.ObjectTypeCode!.Value);
        var formCount = (await _connection.Service.RetrieveMultipleAsync(forms, Token)).Entities.Count;
        var viewCount = (await _connection.Service.RetrieveMultipleAsync(views, Token)).Entities.Count;
        return string.Join(",", entity.EntityMetadata.Attributes.Select(attribute => attribute.LogicalName).Order(StringComparer.Ordinal)) + $"|forms={formCount}|views={viewCount}";
    }

    private static Dictionary<string, JsonElement> Args(object arguments) =>
        JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(JsonSerializer.Serialize(arguments))!;

    private static JsonObject Json(CallToolResult result) => JsonNode.Parse(((TextContentBlock)result.Content.Single()).Text)!.AsObject();

    private static string? Error(CallToolResult result) => result.IsError == true ? (string?)Json(result)["error"]!["code"] : null;

    private async Task<JsonObject> CallAsync(string tool, object arguments)
    {
        var result = await _dispatcher.CallAsync(tool, Args(arguments), Token);
        Assert.IsNull(Error(result), Json(result).ToJsonString());
        return Json(result);
    }

    private Task<JsonObject> PreviewAsync(string tool, object arguments) => CallAsync(tool, arguments);

    private async Task ConfirmAsync(string tool, object arguments, JsonObject preview)
    {
        Assert.AreEqual("confirmationRequired", (string?)preview["status"], preview.ToJsonString());
        var withToken = Args(arguments);
        withToken[WriteTool.TokenArgument] = JsonSerializer.SerializeToElement(preview[WriteTool.TokenArgument]!.GetValue<string>());
        var result = await _dispatcher.CallAsync(tool, withToken, Token);
        Assert.IsNull(Error(result), Json(result).ToJsonString());
        Assert.AreEqual("executed", (string?)Json(result)["status"]);
    }

    private sealed class NullAuditSink : IAuditSink
    {
        public void Write(AuditEntry entry)
        {
        }
    }
}
