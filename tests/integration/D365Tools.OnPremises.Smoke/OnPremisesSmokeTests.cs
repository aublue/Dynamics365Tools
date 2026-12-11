// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.Linq;
using System.ServiceModel;
using System.Threading;
using System.Threading.Tasks;
using D365Tools.Connection.Authentication;
using D365Tools.Connection.Dataverse;
using D365Tools.Connection.Platform;
using D365Tools.Connection.Profiles;
using D365Tools.Connection.Secrets;
using D365Tools.Runtime.Errors;
using Microsoft.Crm.Sdk.Messages;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.PowerPlatform.Dataverse.Client;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Messages;
using Microsoft.Xrm.Sdk.Metadata;
using Microsoft.Xrm.Sdk.Metadata.Query;
using Microsoft.Xrm.Sdk.Query;

namespace D365Tools.OnPremises.Smoke;

/// <summary>
/// The requests the tools send, run against a live on-premises organization through the Windows connector and the
/// connection factory. Generic, late-bound code on purpose: it checks the generic client, not business logic.
/// </summary>
[TestClass]
public sealed class OnPremisesSmokeTests
{
    private const string Prefix = "d365t-smoke ";
    private const string SolutionName = "D365ToolsSmoke";
    private const int ObjectDoesNotExist = unchecked((int)0x80040217);

    private static IOrganizationServiceAsync2 _service = null!;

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
        var connection = await factory.ConnectAsync(profile, new ConnectionRequest(Write: true), context.CancellationToken);
        _service = connection.Service;
    }

    [TestInitialize]
    public void RequireEnvironment()
    {
        if (_service is null)
        {
            Assert.Inconclusive("Set D365T_LIVE_URL, D365T_LIVE_USER and D365T_LIVE_PASSWORD to run the live smoke tests.");
        }
    }

    [TestMethod]
    public async Task WhoAmI_And_RetrieveVersion()
    {
        var whoAmI = (WhoAmIResponse)await _service.ExecuteAsync(new WhoAmIRequest(), Token);
        var version = (RetrieveVersionResponse)await _service.ExecuteAsync(new RetrieveVersionRequest(), Token);

        Assert.AreNotEqual(Guid.Empty, whoAmI.UserId);
        Assert.AreNotEqual(Guid.Empty, whoAmI.OrganizationId);
        StringAssert.StartsWith(version.Version, "9.");
    }

    [TestMethod]
    public async Task RetrieveEntity_Account_HasColumnsOptionsAndRelationships()
    {
        var response = (RetrieveEntityResponse)await _service.ExecuteAsync(
            new RetrieveEntityRequest { LogicalName = "account", EntityFilters = EntityFilters.Entity | EntityFilters.Attributes | EntityFilters.Relationships },
            Token);
        var metadata = response.EntityMetadata;

        Assert.AreEqual("accounts", metadata.EntitySetName);
        Assert.AreEqual("accountid", metadata.PrimaryIdAttribute);
        Assert.IsFalse(string.IsNullOrEmpty(metadata.DisplayName.UserLocalizedLabel?.Label));
        var industry = (PicklistAttributeMetadata)metadata.Attributes.Single(column => column.LogicalName == "industrycode");
        Assert.IsTrue(industry.OptionSet.Options.Count > 0);
        var state = (StateAttributeMetadata)metadata.Attributes.Single(column => column.LogicalName == "statecode");
        Assert.AreEqual(2, state.OptionSet.Options.Count);
        var parent = (LookupAttributeMetadata)metadata.Attributes.Single(column => column.LogicalName == "parentaccountid");
        CollectionAssert.Contains(parent.Targets, "account");
        Assert.IsTrue(metadata.ManyToOneRelationships.Length > 0);
        Assert.IsTrue(metadata.OneToManyRelationships.Length > 0);
    }

    [TestMethod]
    public async Task RetrieveMetadataChanges_Index_ThenDelta()
    {
        var query = new EntityQueryExpression
        {
            Properties = new MetadataPropertiesExpression("LogicalName", "EntitySetName", "Attributes"),
            Criteria = new MetadataFilterExpression(LogicalOperator.And) { Conditions = { new MetadataConditionExpression("LogicalName", MetadataConditionOperator.Equals, "account") } },
            AttributeQuery = new AttributeQueryExpression { Properties = new MetadataPropertiesExpression("LogicalName", "AttributeType") },
        };
        var full = (RetrieveMetadataChangesResponse)await _service.ExecuteAsync(
            new RetrieveMetadataChangesRequest { Query = query, DeletedMetadataFilters = DeletedMetadataFilters.Entity | DeletedMetadataFilters.Attribute },
            Token);
        var delta = (RetrieveMetadataChangesResponse)await _service.ExecuteAsync(
            new RetrieveMetadataChangesRequest { Query = query, ClientVersionStamp = full.ServerVersionStamp, DeletedMetadataFilters = DeletedMetadataFilters.Entity | DeletedMetadataFilters.Attribute },
            Token);

        var account = full.EntityMetadata.Single();
        Assert.AreEqual("accounts", account.EntitySetName);
        Assert.IsTrue(account.Attributes.Any(column => column.LogicalName == "name" && column.AttributeType == AttributeTypeCode.String));
        Assert.IsFalse(string.IsNullOrEmpty(full.ServerVersionStamp));
        Assert.AreEqual(0, delta.EntityMetadata.Count);
        Assert.IsFalse(string.IsNullOrEmpty(delta.ServerVersionStamp));
    }

    [TestMethod]
    public async Task RetrieveOptionSet_GlobalChoice_And_MissingOne()
    {
        var all = await _service.RetrieveMultipleAsync(new QueryExpression("account") { TopCount = 1 }, Token);
        Assert.IsNotNull(all);

        var fault = await Assert.ThrowsExactlyAsync<FaultException<OrganizationServiceFault>>(
            () => _service.ExecuteAsync(new RetrieveOptionSetRequest { Name = "d365t_doesnotexist" }, Token));
        Assert.AreNotEqual(0, fault.Detail.ErrorCode);
    }

    [TestMethod]
    public async Task Crud_TypedValues_RoundTrip()
    {
        var id = await _service.CreateAsync(
            new Entity("account")
            {
                ["name"] = Prefix + "crud",
                ["revenue"] = new Money(1234.5m),
                ["industrycode"] = new OptionSetValue(1),
                ["numberofemployees"] = 42,
                ["donotemail"] = true,
            },
            Token);
        try
        {
            // lastusedincampaign cannot be set on create, only on update.
            await _service.UpdateAsync(new Entity("account", id) { ["lastusedincampaign"] = new DateTime(2024, 5, 6, 7, 8, 9, DateTimeKind.Utc) }, Token);
            var row = await _service.RetrieveAsync("account", id, new ColumnSet("name", "revenue", "industrycode", "numberofemployees", "donotemail", "lastusedincampaign", "ownerid"), Token);
            Assert.AreEqual(id, row.Id);
            Assert.AreEqual(1234.5m, row.GetAttributeValue<Money>("revenue").Value);
            Assert.AreEqual(1, row.GetAttributeValue<OptionSetValue>("industrycode").Value);
            Assert.AreEqual(42, row.GetAttributeValue<int>("numberofemployees"));
            Assert.IsTrue(row.GetAttributeValue<bool>("donotemail"));
            Assert.AreEqual(new DateTime(2024, 5, 6, 7, 8, 9, DateTimeKind.Utc), row.GetAttributeValue<DateTime>("lastusedincampaign"));
            Assert.AreEqual("systemuser", row.GetAttributeValue<EntityReference>("ownerid").LogicalName);
            Assert.IsTrue(row.FormattedValues.ContainsKey("industrycode"));

            await _service.UpdateAsync(new Entity("account", id) { ["name"] = Prefix + "crud updated", ["revenue"] = null }, Token);
            var updated = await _service.RetrieveAsync("account", id, new ColumnSet(true), Token);
            Assert.AreEqual(Prefix + "crud updated", updated.GetAttributeValue<string>("name"));
            Assert.IsFalse(updated.Contains("revenue"));
            Assert.IsFalse(string.IsNullOrEmpty(updated.RowVersion));
        }
        finally
        {
            await _service.DeleteAsync("account", id, Token);
        }

        var missing = await Assert.ThrowsExactlyAsync<FaultException<OrganizationServiceFault>>(() => _service.RetrieveAsync("account", id, new ColumnSet("name"), Token));
        Assert.AreEqual(ObjectDoesNotExist, missing.Detail.ErrorCode);
        var update = await Assert.ThrowsExactlyAsync<FaultException<OrganizationServiceFault>>(() => _service.UpdateAsync(new Entity("account", id) { ["name"] = "x" }, Token));
        Assert.AreEqual(ObjectDoesNotExist, update.Detail.ErrorCode);
    }

    [TestMethod]
    public async Task Update_WithStaleRowVersion_FailsWithConcurrencyFault()
    {
        var id = await _service.CreateAsync(new Entity("account") { ["name"] = Prefix + "concurrency" }, Token);
        try
        {
            var row = await _service.RetrieveAsync("account", id, new ColumnSet("name"), Token);
            await _service.UpdateAsync(new Entity("account", id) { ["name"] = Prefix + "concurrency 2" }, Token);
            var stale = new Entity("account", id) { RowVersion = row.RowVersion, ["name"] = Prefix + "concurrency 3" };

            var fault = await Assert.ThrowsExactlyAsync<FaultException<OrganizationServiceFault>>(
                () => _service.ExecuteAsync(new UpdateRequest { Target = stale, ConcurrencyBehavior = ConcurrencyBehavior.IfRowVersionMatches }, Token));

            Assert.AreEqual(unchecked((int)0x80060882), fault.Detail.ErrorCode);
        }
        finally
        {
            await _service.DeleteAsync("account", id, Token);
        }
    }

    [TestMethod]
    public async Task LookupBind_LinkEntity_AliasedValues_AndClearing()
    {
        var account = await _service.CreateAsync(new Entity("account") { ["name"] = Prefix + "parent" }, Token);
        var contact = await _service.CreateAsync(new Entity("contact") { ["lastname"] = Prefix + "child", ["parentcustomerid"] = new EntityReference("account", account) }, Token);
        try
        {
            var row = await _service.RetrieveAsync("contact", contact, new ColumnSet("parentcustomerid"), Token);
            Assert.AreEqual(new EntityReference("account", account), row.GetAttributeValue<EntityReference>("parentcustomerid"));
            Assert.AreEqual(Prefix + "parent", row.GetAttributeValue<EntityReference>("parentcustomerid").Name);

            var query = new QueryExpression("contact") { ColumnSet = new ColumnSet("lastname") };
            query.Criteria.AddCondition("contactid", ConditionOperator.Equal, contact);
            var link = query.AddLink("account", "parentcustomerid", "accountid");
            link.EntityAlias = "parent";
            link.Columns = new ColumnSet("name", "ownerid");
            var joined = (await _service.RetrieveMultipleAsync(query, Token)).Entities.Single();
            Assert.AreEqual(Prefix + "parent", joined.GetAttributeValue<AliasedValue>("parent.name").Value);
            Assert.IsInstanceOfType<EntityReference>(joined.GetAttributeValue<AliasedValue>("parent.ownerid").Value);

            var fetch = "<fetch><entity name='contact'><attribute name='lastname'/><filter><condition attribute='contactid' operator='eq' value='" + contact
                + "'/></filter><link-entity name='account' from='accountid' to='parentcustomerid'><attribute name='name'/></link-entity></entity></fetch>";
            var fetched = (await _service.RetrieveMultipleAsync(new FetchExpression(fetch), Token)).Entities.Single();
            Assert.AreEqual(Prefix + "child", fetched.GetAttributeValue<string>("lastname"));
            Assert.AreEqual(1, fetched.Attributes.Count(attribute => attribute.Value is AliasedValue { AttributeLogicalName: "name" }));

            await _service.UpdateAsync(new Entity("contact", contact) { ["parentcustomerid"] = null }, Token);
            var cleared = await _service.RetrieveAsync("contact", contact, new ColumnSet("parentcustomerid"), Token);
            Assert.IsFalse(cleared.Contains("parentcustomerid"));
        }
        finally
        {
            await _service.DeleteAsync("contact", contact, Token);
            await _service.DeleteAsync("account", account, Token);
        }
    }

    [TestMethod]
    public async Task Paging_And_LongInQuery()
    {
        var ids = new List<Guid>();
        try
        {
            for (var index = 0; index < 3; index++)
            {
                ids.Add(await _service.CreateAsync(new Entity("account") { ["name"] = Prefix + "page " + index }, Token));
            }

            var query = new QueryExpression("account") { ColumnSet = new ColumnSet("name"), PageInfo = new PagingInfo { Count = 2, PageNumber = 1 } };
            query.Criteria.AddCondition("accountid", ConditionOperator.In, [.. ids.Cast<object>(), .. Enumerable.Range(0, 80).Select(_ => (object)Guid.NewGuid())]);
            query.AddOrder("name", OrderType.Ascending);
            var first = await _service.RetrieveMultipleAsync(query, Token);
            query.PageInfo.PageNumber = 2;
            query.PageInfo.PagingCookie = first.PagingCookie;
            var second = await _service.RetrieveMultipleAsync(query, Token);

            Assert.AreEqual(2, first.Entities.Count);
            Assert.IsTrue(first.MoreRecords);
            Assert.IsFalse(string.IsNullOrEmpty(first.PagingCookie));
            Assert.AreEqual(Prefix + "page 2", second.Entities.Single().GetAttributeValue<string>("name"));
            Assert.IsFalse(second.MoreRecords);
        }
        finally
        {
            foreach (var id in ids)
            {
                await _service.DeleteAsync("account", id, Token);
            }
        }
    }

    [TestMethod]
    public async Task ExecuteMultiple_StopsAtFirstFault_OrContinues()
    {
        var missing = Guid.NewGuid();
        var requests = new OrganizationRequestCollection
        {
            new CreateRequest { Target = new Entity("account") { ["name"] = Prefix + "multiple 1" } },
            new DeleteRequest { Target = new EntityReference("account", missing) },
            new CreateRequest { Target = new Entity("account") { ["name"] = Prefix + "multiple 2" } },
        };

        var stopped = (ExecuteMultipleResponse)await _service.ExecuteAsync(new ExecuteMultipleRequest { Requests = requests, Settings = new ExecuteMultipleSettings() }, Token);
        var continued = (ExecuteMultipleResponse)await _service.ExecuteAsync(
            new ExecuteMultipleRequest { Requests = requests, Settings = new ExecuteMultipleSettings { ContinueOnError = true, ReturnResponses = true } },
            Token);
        var created = await Names(Prefix + "multiple");
        foreach (var row in created)
        {
            await _service.DeleteAsync("account", row.Id, Token);
        }

        Assert.IsTrue(stopped.IsFaulted);
        Assert.AreEqual(1, stopped.Responses.Single().RequestIndex);
        Assert.AreEqual(ObjectDoesNotExist, stopped.Responses.Single().Fault.ErrorCode);
        Assert.AreEqual(3, continued.Responses.Count);
        Assert.AreEqual(3, created.Count);
    }

    [TestMethod]
    public async Task ExecuteTransaction_RollsBackOnFault()
    {
        var requests = new OrganizationRequestCollection
        {
            new CreateRequest { Target = new Entity("account") { ["name"] = Prefix + "transaction" } },
            new DeleteRequest { Target = new EntityReference("account", Guid.NewGuid()) },
        };

        await Assert.ThrowsExactlyAsync<FaultException<OrganizationServiceFault>>(
            () => _service.ExecuteAsync(new ExecuteTransactionRequest { Requests = requests }, Token));
        var ok = (ExecuteTransactionResponse)await _service.ExecuteAsync(
            new ExecuteTransactionRequest { Requests = [requests[0]], ReturnResponses = true },
            Token);
        var created = await Names(Prefix + "transaction");
        foreach (var row in created)
        {
            await _service.DeleteAsync("account", row.Id, Token);
        }

        Assert.AreEqual(((CreateResponse)ok.Responses.Single()).id, created.Single().Id);
    }

    [TestMethod]
    public async Task AssociateAndDisassociate_ManyToMany()
    {
        var account = await _service.CreateAsync(new Entity("account") { ["name"] = Prefix + "n:n" }, Token);
        var lead = await _service.CreateAsync(new Entity("lead") { ["lastname"] = Prefix + "n:n", ["subject"] = Prefix + "n:n" }, Token);
        try
        {
            var relationship = new Relationship("accountleads_association");
            await _service.AssociateAsync("account", account, relationship, [new EntityReference("lead", lead)], Token);
            var linked = await Pairs(account);
            await _service.DisassociateAsync("account", account, relationship, [new EntityReference("lead", lead)], Token);
            var unlinked = await Pairs(account);

            Assert.AreEqual(lead, linked.Single().GetAttributeValue<Guid>("leadid"));
            Assert.AreEqual(0, unlinked.Count);
        }
        finally
        {
            await _service.DeleteAsync("lead", lead, Token);
            await _service.DeleteAsync("account", account, Token);
        }
    }

    [TestMethod]
    public async Task SetState_DeactivatesAndActivates()
    {
        var id = await _service.CreateAsync(new Entity("account") { ["name"] = Prefix + "state" }, Token);
        try
        {
            await _service.ExecuteAsync(new SetStateRequest { EntityMoniker = new EntityReference("account", id), State = new OptionSetValue(1), Status = new OptionSetValue(2) }, Token);
            var inactive = await _service.RetrieveAsync("account", id, new ColumnSet("statecode"), Token);
            await _service.UpdateAsync(new Entity("account", id) { ["statecode"] = new OptionSetValue(0), ["statuscode"] = new OptionSetValue(1) }, Token);
            var active = await _service.RetrieveAsync("account", id, new ColumnSet("statecode"), Token);

            Assert.AreEqual(1, inactive.GetAttributeValue<OptionSetValue>("statecode").Value);
            Assert.AreEqual(0, active.GetAttributeValue<OptionSetValue>("statecode").Value);
        }
        finally
        {
            await _service.DeleteAsync("account", id, Token);
        }
    }

    [TestMethod]
    public async Task ExportSolution_Unmanaged_And_ImportSolutionAsync()
    {
        await EnsureSolutionAsync();

        var export = (ExportSolutionResponse)await _service.ExecuteAsync(new ExportSolutionRequest { SolutionName = SolutionName, Managed = false }, Token);
        Assert.AreEqual((byte)'P', export.ExportSolutionFile[0]);
        Assert.AreEqual((byte)'K', export.ExportSolutionFile[1]);

        var import = (ImportSolutionAsyncResponse)await _service.ExecuteAsync(
            new ImportSolutionAsyncRequest { CustomizationFile = export.ExportSolutionFile, OverwriteUnmanagedCustomizations = false, PublishWorkflows = true },
            Token);
        Assert.AreNotEqual(Guid.Empty, import.AsyncOperationId);
        var status = 0;
        for (var attempt = 0; attempt < 60 && status is not (30 or 31 or 32); attempt++)
        {
            await Task.Delay(TimeSpan.FromSeconds(2), Token);
            var job = await _service.RetrieveAsync("asyncoperation", import.AsyncOperationId, new ColumnSet("statuscode", "message", "friendlymessage"), Token);
            status = job.GetAttributeValue<OptionSetValue>("statuscode").Value;
        }

        Assert.AreEqual(30, status);
        await _service.ExecuteAsync(new PublishXmlRequest { ParameterXml = "<importexportxml><webresources></webresources></importexportxml>" }, Token);
    }

    [TestMethod]
    public async Task UnsupportedRequest_ThrowsTranslatedError()
    {
        var exception = await Assert.ThrowsExactlyAsync<D365Exception>(() => _service.ExecuteAsync(new StageAndUpgradeAsyncRequest(), Token));

        Assert.AreEqual("connection.webApi.requestUnsupported", exception.Error.Key.Value);
    }

    private async Task<List<Entity>> Names(string prefix)
    {
        var query = new QueryExpression("account") { ColumnSet = new ColumnSet("name") };
        query.Criteria.AddCondition("name", ConditionOperator.BeginsWith, prefix);
        return [.. (await _service.RetrieveMultipleAsync(query, Token)).Entities];
    }

    private async Task<List<Entity>> Pairs(Guid account)
    {
        var query = new QueryExpression("accountleads") { ColumnSet = new ColumnSet("leadid") };
        query.Criteria.AddCondition("accountid", ConditionOperator.Equal, account);
        return [.. (await _service.RetrieveMultipleAsync(query, Token)).Entities];
    }

    private async Task EnsureSolutionAsync()
    {
        var solutions = new QueryExpression("solution") { ColumnSet = new ColumnSet("uniquename") };
        solutions.Criteria.AddCondition("uniquename", ConditionOperator.Equal, SolutionName);
        if ((await _service.RetrieveMultipleAsync(solutions, Token)).Entities.Count > 0)
        {
            return;
        }

        var publishers = new QueryExpression("publisher") { ColumnSet = new ColumnSet("uniquename") };
        publishers.Criteria.AddCondition("uniquename", ConditionOperator.Equal, "d365tsmoke");
        var publisher = (await _service.RetrieveMultipleAsync(publishers, Token)).Entities.FirstOrDefault()?.Id
            ?? await _service.CreateAsync(
                new Entity("publisher") { ["uniquename"] = "d365tsmoke", ["friendlyname"] = "D365Tools smoke", ["customizationprefix"] = "dsmk", ["customizationoptionvalueprefix"] = 72345 },
                Token);
        await _service.CreateAsync(
            new Entity("solution") { ["uniquename"] = SolutionName, ["friendlyname"] = "D365Tools smoke", ["version"] = "1.0.0.0", ["publisherid"] = new EntityReference("publisher", publisher) },
            Token);
    }
}
