// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.Linq;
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

/// <summary>A dispatcher with the customizing toolset over a substituted service that holds forms, views and column metadata of <c>account</c>.</summary>
internal sealed class FormHarness
{
    public const string Form =
        "<form><tabs>"
        + "<tab name=\"general\" id=\"{11111111-0000-0000-0000-000000000001}\"><labels><label description=\"General\" languagecode=\"1033\" /></labels><columns>"
        + "<column width=\"50%\"><sections><section name=\"main\" id=\"{22222222-0000-0000-0000-000000000001}\" columns=\"2\"><labels><label description=\"Main\" languagecode=\"1033\" /></labels><rows>"
        + "<row><cell id=\"{c0000000-0000-0000-0000-000000000001}\"><labels><label description=\"Account Name\" languagecode=\"1033\" /></labels><control id=\"name\" classid=\"{4273EDBD-AC1D-40D3-9FB2-095C621B552D}\" datafieldname=\"name\" /></cell>"
        + "<cell id=\"{c0000000-0000-0000-0000-000000000002}\"><control id=\"emailaddress1\" classid=\"{ADA2203E-B4CD-49BE-9DDF-234642B43B52}\" datafieldname=\"emailaddress1\" disabled=\"true\" /></cell></row>"
        + "<row><cell id=\"{c0000000-0000-0000-0000-000000000003}\" showlabel=\"false\"><control id=\"description\" classid=\"{E0DECE4B-6FC8-4A8F-A065-082708572369}\" datafieldname=\"description\" /></cell>"
        + "<cell id=\"{c0000000-0000-0000-0000-000000000004}\" visible=\"false\"><control id=\"numberofemployees\" classid=\"{C6D124CA-7EDA-4A60-AEA9-7FB8D318B68F}\" datafieldname=\"numberofemployees\" /></cell></row>"
        + "</rows></section></sections></column>"
        + "<column width=\"50%\"><sections><section name=\"side\" id=\"{22222222-0000-0000-0000-000000000002}\" showlabel=\"false\" visible=\"false\"><labels><label description=\"Side\" languagecode=\"1033\" /></labels><rows>"
        + "<row><cell id=\"{c0000000-0000-0000-0000-000000000005}\" colspan=\"2\"><control id=\"ownerid\" classid=\"{270BD3DB-D9AF-4782-9025-509E298DEC0A}\" datafieldname=\"ownerid\" /></cell></row>"
        + "<row><cell id=\"{c0000000-0000-0000-0000-000000000006}\" rowspan=\"2\"><control id=\"Contacts\" classid=\"{E7A81278-8635-4D9E-8D4D-59480B391C5B}\" /></cell><cell id=\"{c0000000-0000-0000-0000-000000000007}\" userspacer=\"true\" /></row>"
        + "</rows></section></sections></column></columns></tab>"
        + "<tab name=\"more\" id=\"{11111111-0000-0000-0000-000000000002}\" visible=\"false\" expanded=\"false\" showlabel=\"false\"><columns><column width=\"100%\"><sections>"
        + "<section name=\"extra\" id=\"{22222222-0000-0000-0000-000000000003}\"><rows><row><cell id=\"{c0000000-0000-0000-0000-000000000008}\"><control id=\"unknowncolumn\" classid=\"{4273EDBD-AC1D-40D3-9FB2-095C621B552D}\" datafieldname=\"unknowncolumn\" /></cell></row></rows></section>"
        + "</sections></column></columns></tab>"
        + "</tabs>"
        + "<header id=\"{33333333-0000-0000-0000-000000000001}\"><rows><row><cell id=\"{c0000000-0000-0000-0000-000000000009}\"><control id=\"header_revenue\" classid=\"{533B9E00-756B-4312-95A0-DC888637AC78}\" datafieldname=\"revenue\" /></cell></row></rows></header>"
        + "<footer><rows><row><cell id=\"{c0000000-0000-0000-0000-00000000000a}\"><control id=\"footer_name\" classid=\"{4273EDBD-AC1D-40D3-9FB2-095C621B552D}\" datafieldname=\"name\" /></cell></row></rows></footer>"
        + "<events><event name=\"onload\" application=\"false\" active=\"false\" /></events>"
        + "</form>";

    public static readonly Guid Main = Guid.Parse("00000000-0000-0000-0000-0000000000f1");
    public static readonly Guid Card = Guid.Parse("00000000-0000-0000-0000-0000000000f2");
    public static readonly Guid Locked = Guid.Parse("00000000-0000-0000-0000-0000000000f3");
    public static readonly Guid AccountView = Guid.Parse("00000000-0000-0000-0000-0000000000a1");
    public static readonly Guid ContactView = Guid.Parse("00000000-0000-0000-0000-0000000000a2");

    public FormHarness(EnvironmentType type = EnvironmentType.Dev, int budget = McpSettings.DefaultResponseBudget, D365Tools.Mcp.Safeguards.AccessPolicy? access = null)
    {
        var settings = Fixtures.Settings(budget: budget) with { AllowWrite = true, Toolsets = new HashSet<Toolset> { Toolset.Customizing }, Access = access ?? D365Tools.Mcp.Safeguards.AccessPolicy.Default };
        Dispatcher = Fixtures.Dispatcher(Service, settings, Audit, connection: Fixtures.Connection(Service, type, canWrite: true), writes: Fixtures.Writes(settings));
        Records[Main] = FormRow(Main, "Information", 2, Form);
        Records[Card] = FormRow(Card, "Card", 11, Form);
        Records[Locked] = FormRow(Locked, "Locked", 7, Form, customizable: false);
        Records[AccountView] = new Entity("savedquery", AccountView) { ["name"] = "Active Accounts", ["returnedtypecode"] = "account", ["querytype"] = 0 };
        Records[ContactView] = new Entity("savedquery", ContactView) { ["name"] = "Active Contacts", ["returnedtypecode"] = "contact", ["querytype"] = 0 };
        Service.RetrieveAsync(Arg.Any<string>(), Arg.Any<Guid>(), Arg.Any<ColumnSet>(), Arg.Any<CancellationToken>()).Returns(call =>
        {
            Columns.Add(call.ArgAt<ColumnSet>(2));
            return Task.FromResult(Records[call.ArgAt<Guid>(1)]);
        });
        Service.RetrieveMultipleAsync(Arg.Any<QueryBase>(), Arg.Any<CancellationToken>()).Returns(call =>
        {
            Queries.Add((QueryExpression)call.Arg<QueryBase>());
            return Task.FromResult(new EntityCollection([.. Listed]));
        });
        Service.ExecuteAsync(Arg.Any<OrganizationRequest>(), Arg.Any<CancellationToken>()).Returns(call => Answer(call.Arg<OrganizationRequest>()));
        Service.UpdateAsync(Arg.Any<Entity>(), Arg.Any<CancellationToken>()).Returns(call =>
        {
            Written.Add(call.Arg<Entity>());
            return Task.CompletedTask;
        });
    }

    public IOrganizationServiceAsync2 Service { get; } = Fixtures.Service();

    public RecordingAuditSink Audit { get; } = new();

    public ToolDispatcher Dispatcher { get; }

    public Dictionary<Guid, Entity> Records { get; } = [];

    public List<Entity> Listed { get; } = [];

    public List<QueryExpression> Queries { get; } = [];

    public List<ColumnSet> Columns { get; } = [];

    public List<OrganizationRequest> Requests { get; } = [];

    public List<Entity> Written { get; } = [];

    public List<AttributeMetadata> Attributes { get; } =
    [
        Text("name", "Account Name", AttributeRequiredLevel.ApplicationRequired),
        new StringAttributeMetadata { LogicalName = "emailaddress1", Format = StringFormat.Email, DisplayName = Label("Email") },
        new MemoAttributeMetadata { LogicalName = "description", DisplayName = Label("Description") },
        new IntegerAttributeMetadata { LogicalName = "numberofemployees", Format = IntegerFormat.None, DisplayName = Label("Employees") },
        new IntegerAttributeMetadata { LogicalName = "timezoneruleversionnumber", Format = IntegerFormat.TimeZone },
        new MoneyAttributeMetadata { LogicalName = "revenue", DisplayName = Label("Revenue") },
        new LookupAttributeMetadata { LogicalName = "ownerid", RequiredLevel = new AttributeRequiredLevelManagedProperty(AttributeRequiredLevel.SystemRequired) }.With(nameof(AttributeMetadata.AttributeType), (AttributeTypeCode?)AttributeTypeCode.Owner),
        new LookupAttributeMetadata { LogicalName = "parentaccountid", DisplayName = Label("Parent") },
        new MultiSelectPicklistAttributeMetadata { LogicalName = "tags" },
        new PicklistAttributeMetadata { LogicalName = "industrycode", RequiredLevel = new AttributeRequiredLevelManagedProperty(AttributeRequiredLevel.Recommended) },
        new UniqueIdentifierAttributeMetadata { LogicalName = "accountid" },
        new StringAttributeMetadata { LogicalName = "hidden" }.With(nameof(AttributeMetadata.IsValidForForm), (bool?)false),
        new AttributeMetadata { LogicalName = "untyped" },
    ];

    public IEnumerable<string> RequestNames => Requests.Select(request => request.RequestName);

    public static Entity FormRow(Guid id, string name, int type, string xml, bool customizable = true) => new("systemform", id)
    {
        ["formid"] = id,
        ["name"] = name,
        ["type"] = new OptionSetValue(type),
        ["objecttypecode"] = "account",
        ["description"] = name == "Information" ? "The main form" : null,
        ["isdefault"] = type == 2,
        ["formactivationstate"] = new OptionSetValue(type == 11 ? 0 : 1),
        ["ismanaged"] = type == 11,
        ["iscustomizable"] = new BooleanManagedProperty(customizable),
        ["formxml"] = xml,
    };

    public static Label Label(string text, int language = 1033) => new(text, language);

    public async Task<CallToolResult> Call(string tool, string json) =>
        await Dispatcher.CallAsync(tool, Fixtures.Args(json), NoConfirmationChannel.Instance, CancellationToken.None);

    public async Task<CallToolResult> PreviewAndConfirm(string tool, string json)
    {
        var preview = Fixtures.Json(await Call(tool, json));
        var token = preview["confirmationToken"]!.GetValue<string>();
        Requests.Clear();
        return await Call(tool, json[..^1] + ",\"confirmationToken\":\"" + token + "\"}");
    }

    public T Single<T>()
        where T : OrganizationRequest => Requests.OfType<T>().Single();

    private static StringAttributeMetadata Text(string name, string label, AttributeRequiredLevel level) =>
        new() { LogicalName = name, DisplayName = Label(label), RequiredLevel = new AttributeRequiredLevelManagedProperty(level), Format = StringFormat.Text };

    private Task<OrganizationResponse> Answer(OrganizationRequest request)
    {
        Requests.Add(request);
        OrganizationResponse response = request switch
        {
            RetrieveMetadataChangesRequest changes => new RetrieveMetadataChangesResponse { Results = { ["EntityMetadata"] = Metadata(changes) } },
            RetrieveProvisionedLanguagesRequest => new RetrieveProvisionedLanguagesResponse { Results = { ["RetrieveProvisionedLanguages"] = new[] { 1033, 1031 } } },
            _ => new OrganizationResponse(),
        };
        return Task.FromResult(response);
    }

    // The type code request asks for ObjectTypeCode; the column request for the attributes.
    private EntityMetadataCollection Metadata(RetrieveMetadataChangesRequest request)
    {
        var collection = new EntityMetadataCollection();
        if ((string)request.Query.Criteria.Conditions[0].Value != "account")
        {
            return collection;
        }

        var entity = request.Query.Properties.PropertyNames.Contains(nameof(EntityMetadata.Attributes))
            ? SdkMetadata.Entity("account", null, [.. Attributes])
            : new EntityMetadata { LogicalName = "account" }.With(nameof(EntityMetadata.ObjectTypeCode), (int?)1);
        collection.Add(entity);
        return collection;
    }
}
