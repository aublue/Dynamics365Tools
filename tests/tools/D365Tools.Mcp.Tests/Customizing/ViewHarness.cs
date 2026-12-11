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
using Microsoft.Xrm.Sdk.Metadata.Query;
using Microsoft.Xrm.Sdk.Query;
using ModelContextProtocol.Protocol;
using NSubstitute;

namespace D365Tools.Mcp.Tests.Customizing;

/// <summary>A dispatcher with the customizing toolset over a substituted service that holds a few system views of <c>account</c>.</summary>
internal sealed class ViewHarness
{
    public const string Fetch =
        "<fetch version=\"1.0\" mapping=\"logical\"><entity name=\"account\"><attribute name=\"accountid\" /><attribute name=\"name\" /><attribute name=\"createdon\" />"
        + "<order attribute=\"name\" descending=\"false\" /><filter type=\"and\"><condition attribute=\"statecode\" operator=\"eq\" value=\"0\" /></filter></entity></fetch>";

    public const string Layout =
        "<grid name=\"resultset\" object=\"1\" jump=\"name\" select=\"1\" icon=\"1\" preview=\"1\"><row name=\"result\" id=\"accountid\">"
        + "<cell name=\"name\" width=\"300\" /><cell name=\"createdon\" width=\"125\" /></row></grid>";

    public const string QuickFindFetch =
        "<fetch><entity name=\"account\"><attribute name=\"accountid\" /><attribute name=\"name\" />"
        + "<filter type=\"or\" isquickfindfields=\"1\"><condition attribute=\"name\" operator=\"like\" value=\"{0}\" /></filter></entity></fetch>";

    public static readonly Guid Active = Guid.Parse("00000000-0000-0000-0000-00000000000a");
    public static readonly Guid Custom = Guid.Parse("00000000-0000-0000-0000-00000000000c");
    public static readonly Guid QuickFind = Guid.Parse("00000000-0000-0000-0000-000000000004");
    public static readonly Guid Inactive = Guid.Parse("00000000-0000-0000-0000-00000000000d");
    public static readonly Guid Managed = Guid.Parse("00000000-0000-0000-0000-00000000000e");
    public static readonly Guid Locked = Guid.Parse("00000000-0000-0000-0000-00000000000f");
    public static readonly Guid Disabled = Guid.Parse("00000000-0000-0000-0000-000000000010");
    public static readonly Guid Created = Guid.Parse("00000000-0000-0000-0000-0000000000ee");

    public ViewHarness(EnvironmentType type = EnvironmentType.Dev, int budget = McpSettings.DefaultResponseBudget, D365Tools.Mcp.Safeguards.AccessPolicy? access = null)
    {
        var settings = Fixtures.Settings(budget: budget) with { AllowWrite = true, Toolsets = new HashSet<Toolset> { Toolset.Customizing }, Access = access ?? D365Tools.Mcp.Safeguards.AccessPolicy.Default };
        Dispatcher = Fixtures.Dispatcher(Service, settings, Audit, connection: Fixtures.Connection(Service, type, canWrite: true), writes: Fixtures.Writes(settings));
        Views[Active] = View(Active, "Active Accounts", isDefault: true, canBeDeleted: false);
        Views[Custom] = View(Custom, "My Custom");
        Views[QuickFind] = View(QuickFind, "Quick Find Accounts", queryType: 4, isDefault: true, canBeDeleted: false, fetch: QuickFindFetch, layout: "<grid object=\"1\" jump=\"name\"><row id=\"accountid\"><cell name=\"name\" width=\"300\" /></row></grid>");
        Views[Inactive] = View(Inactive, "Inactive Accounts", canBeDeleted: false);
        Views[Managed] = View(Managed, "Managed View", managed: true);
        Views[Locked] = View(Locked, "Locked View", customizable: false);
        Views[Disabled] = View(Disabled, "Disabled View", active: false);
        Service.RetrieveAsync(ViewRecordEntity, Arg.Any<Guid>(), Arg.Any<ColumnSet>(), Arg.Any<CancellationToken>()).Returns(call =>
        {
            Columns.Add(call.ArgAt<ColumnSet>(2));
            return Task.FromResult(Views[call.ArgAt<Guid>(1)]);
        });
        Service.RetrieveMultipleAsync(Arg.Any<QueryBase>(), Arg.Any<CancellationToken>()).Returns(call =>
        {
            Queries.Add((QueryExpression)call.Arg<QueryBase>());
            return Task.FromResult(new EntityCollection([.. Listed]));
        });
        Service.ExecuteAsync(Arg.Any<OrganizationRequest>(), Arg.Any<CancellationToken>()).Returns(call => Answer(call.Arg<OrganizationRequest>()));
        Service.CreateAsync(Arg.Any<Entity>(), Arg.Any<CancellationToken>()).Returns(call =>
        {
            Written.Add(("create", call.Arg<Entity>()));
            return Task.FromResult(Created);
        });
        Service.UpdateAsync(Arg.Any<Entity>(), Arg.Any<CancellationToken>()).Returns(call =>
        {
            Written.Add(("update", call.Arg<Entity>()));
            return Task.CompletedTask;
        });
        Service.DeleteAsync(Arg.Any<string>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(call =>
        {
            Written.Add(("delete", new Entity(call.ArgAt<string>(0), call.ArgAt<Guid>(1))));
            return Task.CompletedTask;
        });
    }

    private const string ViewRecordEntity = "savedquery";

    public IOrganizationServiceAsync2 Service { get; } = Fixtures.Service();

    public RecordingAuditSink Audit { get; } = new();

    public ToolDispatcher Dispatcher { get; }

    public Dictionary<Guid, Entity> Views { get; } = [];

    public List<Entity> Listed { get; } = [];

    public List<QueryExpression> Queries { get; } = [];

    public List<ColumnSet> Columns { get; } = [];

    public List<OrganizationRequest> Requests { get; } = [];

    public List<(string Operation, Entity Entity)> Written { get; } = [];

    public Dictionary<(Guid, string), Label> Labels { get; } = [];

    public List<EntityMetadata> Metadata { get; } =
    [
        SdkMetadata.Entity(
                "account",
                null,
                Column("accountid"),
                Column("name"),
                Column("createdon"),
                Column("statecode"),
                Column("ownerid"),
                Column("owneridname").With(nameof(AttributeMetadata.IsValidForGrid), (bool?)false),
                Column("secret").With(nameof(AttributeMetadata.IsValidForRead), (bool?)false),
                Column("plain").With(nameof(AttributeMetadata.IsValidForRead), (bool?)null).With(nameof(AttributeMetadata.IsValidForGrid), (bool?)null))
            .With(nameof(EntityMetadata.ObjectTypeCode), (int?)1)
            .With(nameof(EntityMetadata.PrimaryIdAttribute), "accountid")
            .With(nameof(EntityMetadata.PrimaryNameAttribute), "name"),
        SdkMetadata.Entity("systemuser", null, Column("systemuserid"), Column("fullname"), Column("isdisabled"))
            .With(nameof(EntityMetadata.ObjectTypeCode), (int?)8)
            .With(nameof(EntityMetadata.PrimaryIdAttribute), "systemuserid")
            .With(nameof(EntityMetadata.PrimaryNameAttribute), "fullname"),
        new EntityMetadata { LogicalName = "bare" },
    ];

    public IEnumerable<string> RequestNames => Requests.Select(request => request.RequestName);

    public static Entity View(
        Guid id,
        string name,
        int queryType = 0,
        bool isDefault = false,
        bool canBeDeleted = true,
        bool managed = false,
        bool customizable = true,
        bool active = true,
        string fetch = Fetch,
        string layout = Layout) => new(ViewRecordEntity, id)
        {
            ["savedqueryid"] = id,
            ["name"] = name,
            ["description"] = name + " description",
            ["returnedtypecode"] = "account",
            ["querytype"] = queryType,
            ["isdefault"] = isDefault,
            ["isquickfindquery"] = queryType == 4,
            ["statecode"] = new OptionSetValue(active ? 0 : 1),
            ["ismanaged"] = managed,
            ["iscustomizable"] = new BooleanManagedProperty(customizable),
            ["canbedeleted"] = new BooleanManagedProperty(canBeDeleted),
            ["fetchxml"] = fetch,
            ["layoutxml"] = layout,
        };

    public static Label Label(params (string Text, int Language)[] labels)
    {
        var label = new Label();
        foreach (var (text, language) in labels)
        {
            label.LocalizedLabels.Add(new LocalizedLabel(text, language));
        }

        return label;
    }

    public async Task<CallToolResult> Call(string tool, string json) =>
        await Dispatcher.CallAsync(tool, Fixtures.Args(json), NoConfirmationChannel.Instance, CancellationToken.None);

    public async Task<CallToolResult> PreviewAndConfirm(string tool, string json)
    {
        var preview = Fixtures.Json(await Call(tool, json));
        var token = preview["confirmationToken"]!.GetValue<string>();
        Requests.Clear();
        Queries.Clear();
        return await Call(tool, json[..^1] + ",\"confirmationToken\":\"" + token + "\"}");
    }

    public T Single<T>()
        where T : OrganizationRequest => Requests.OfType<T>().Single();

    private static AttributeMetadata Column(string name) =>
        new AttributeMetadata { LogicalName = name }
            .With(nameof(AttributeMetadata.IsValidForRead), (bool?)true)
            .With(nameof(AttributeMetadata.IsValidForGrid), (bool?)true);

    private Task<OrganizationResponse> Answer(OrganizationRequest request)
    {
        Requests.Add(request);
        OrganizationResponse response = request switch
        {
            RetrieveMetadataChangesRequest changes => new RetrieveMetadataChangesResponse { Results = { ["EntityMetadata"] = Collection(Matching(changes.Query.Criteria)) } },
            RetrieveLocLabelsRequest labels => new RetrieveLocLabelsResponse { Results = { ["Label"] = Labels.GetValueOrDefault((labels.EntityMoniker.Id, labels.AttributeName)) ?? new Label() } },
            RetrieveProvisionedLanguagesRequest => new RetrieveProvisionedLanguagesResponse { Results = { ["RetrieveProvisionedLanguages"] = new[] { 1033, 1031 } } },
            _ => new OrganizationResponse(),
        };
        return Task.FromResult(response);
    }

    private static EntityMetadataCollection Collection(IEnumerable<EntityMetadata> entities)
    {
        var collection = new EntityMetadataCollection();
        collection.AddRange(entities);
        return collection;
    }

    private IEnumerable<EntityMetadata> Matching(MetadataFilterExpression criteria)
    {
        var names = criteria.Conditions.Select(condition => (string)condition.Value).ToHashSet(StringComparer.Ordinal);
        return Metadata.Where(entity => names.Contains(entity.LogicalName));
    }
}
