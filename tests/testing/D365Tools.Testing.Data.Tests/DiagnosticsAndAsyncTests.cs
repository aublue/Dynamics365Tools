// SPDX-License-Identifier: MIT

using System;
using System.Linq;
using System.ServiceModel;
using System.Threading;
using System.Threading.Tasks;
using Acme.Model;
using D365Tools.Testing.Data.Metadata;
using Microsoft.Crm.Sdk.Messages;
using Microsoft.PowerPlatform.Dataverse.Client;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Messages;
using Microsoft.Xrm.Sdk.Query;
using static D365Tools.Testing.Data.Tests.TestEnvironment;

namespace D365Tools.Testing.Data.Tests;

[TestClass]
public sealed class DiagnosticsAndAsyncTests
{
    [TestMethod]
    public void Roundtrips_AreCountedPerRequestAndRecorded()
    {
        var service = NewService();

        var id = service.Create(NewAccount("A"));
        service.Retrieve(Account.EntityLogicalName, id, new ColumnSet(Account.Fields.Name));
        service.Retrieve(Account.EntityLogicalName, id, new ColumnSet(Account.Fields.Name));

        Assert.AreEqual(3, service.Diagnostics.TotalRoundtrips);
        Assert.AreEqual(1, service.Diagnostics.RoundtripsOf("Create"));
        Assert.AreEqual(2, service.Diagnostics.RoundtripsOf<RetrieveRequest>());
        Assert.AreEqual(0, service.Diagnostics.RoundtripsOf<DeleteRequest>());
        Assert.AreEqual(2, service.Diagnostics.RoundtripsByRequest["Retrieve"]);
        Assert.IsInstanceOfType<CreateRequest>(service.Diagnostics.Requests[0]);
        Assert.HasCount(3, service.Diagnostics.Requests);
    }

    [TestMethod]
    public void Seed_AndRows_AreNotCounted()
    {
        var service = NewService();

        service.Seed(NewAccount("A"));
        _ = service.Rows<Account>();

        Assert.AreEqual(0, service.Diagnostics.TotalRoundtrips);
    }

    [TestMethod]
    public void AssertRoundtrips_WithinBudget_Passes_OverBudget_Throws()
    {
        var service = NewService();
        service.Create(NewAccount("A"));
        service.Create(NewAccount("B"));
        service.Execute(new WhoAmIRequest());

        service.Diagnostics.AssertRoundtrips(3);
        var exception = Assert.ThrowsExactly<InvalidOperationException>(() => service.Diagnostics.AssertRoundtrips(2));

        Assert.AreEqual("Expected at most 2 roundtrip(s), but 3 were made (Create=2, WhoAmI=1).", exception.Message);
    }

    [TestMethod]
    public void Reset_ForgetsRoundtripsAndWarnings()
    {
        var service = NewService();
        var id = service.Create(NewAccount("A"));
        service.Retrieve(Account.EntityLogicalName, id, new ColumnSet(true));

        service.Diagnostics.Reset();

        Assert.AreEqual(0, service.Diagnostics.TotalRoundtrips);
        Assert.IsEmpty(service.Diagnostics.Requests);
        Assert.IsEmpty(service.Diagnostics.RoundtripsByRequest);
        Assert.IsEmpty(service.Diagnostics.Warnings);
        service.Diagnostics.AssertRoundtrips(0);
    }

    [TestMethod]
    public async Task AsyncMethods_BehaveLikeSynchronousOnes()
    {
        var service = NewService();
        var token = CancellationToken.None;
        service.Metadata.AddRelationship(RelationshipDefinition.OneToMany(
            Account.Relationships.Acme_account_acme_project, Account.EntityLogicalName, Acme_Project.EntityLogicalName, Acme_Project.Fields.Acme_AccountId));
        var relationship = new Relationship(Account.Relationships.Acme_account_acme_project);
        var project = new Acme_Project { Id = Guid.NewGuid() };
        service.Seed(project);

        var id = await ((IOrganizationServiceAsync2)service).CreateAsync(NewAccount("A"), token);
        var second = await ((IOrganizationServiceAsync)service).CreateAsync(NewAccount("B"));
        var returned = await ((IOrganizationServiceAsync2)service).CreateAndReturnAsync(new Account { Name = "C" }, token);
        await ((IOrganizationServiceAsync2)service).UpdateAsync(new Account { Id = id, Name = "A2" }, token);
        await ((IOrganizationServiceAsync)service).UpdateAsync(new Account { Id = second, Name = "B2" });
        var retrieved = await ((IOrganizationServiceAsync2)service).RetrieveAsync(Account.EntityLogicalName, id, new ColumnSet(Account.Fields.Name), token);
        var retrievedSimple = await ((IOrganizationServiceAsync)service).RetrieveAsync(Account.EntityLogicalName, second, new ColumnSet(Account.Fields.Name));
        await ((IOrganizationServiceAsync2)service).AssociateAsync(Account.EntityLogicalName, id, relationship, [project.ToEntityReference()], token);
        var associated = service.Rows<Acme_Project>().Single().Acme_AccountId;
        await ((IOrganizationServiceAsync2)service).DisassociateAsync(Account.EntityLogicalName, id, relationship, [project.ToEntityReference()], token);
        await ((IOrganizationServiceAsync)service).AssociateAsync(Account.EntityLogicalName, second, relationship, [project.ToEntityReference()]);
        var associatedSimple = service.Rows<Acme_Project>().Single().Acme_AccountId;
        await ((IOrganizationServiceAsync)service).DisassociateAsync(Account.EntityLogicalName, second, relationship, [project.ToEntityReference()]);
        var all = await ((IOrganizationServiceAsync2)service).RetrieveMultipleAsync(new QueryExpression(Account.EntityLogicalName), token);
        var allSimple = await ((IOrganizationServiceAsync)service).RetrieveMultipleAsync(new QueryExpression(Account.EntityLogicalName));
        var whoAmI = (WhoAmIResponse)await ((IOrganizationServiceAsync2)service).ExecuteAsync(new WhoAmIRequest(), token);
        var whoAmISimple = (WhoAmIResponse)await ((IOrganizationServiceAsync)service).ExecuteAsync(new WhoAmIRequest());
        await ((IOrganizationServiceAsync2)service).DeleteAsync(Account.EntityLogicalName, id, token);
        await ((IOrganizationServiceAsync)service).DeleteAsync(Account.EntityLogicalName, second);

        Assert.AreEqual("C", returned.ToEntity<Account>().Name);
        Assert.AreEqual(Now, returned.ToEntity<Account>().CreatedOn);
        Assert.AreEqual("A2", retrieved.ToEntity<Account>().Name);
        Assert.AreEqual("B2", retrievedSimple.ToEntity<Account>().Name);
        Assert.AreEqual(id, associated.Id);
        Assert.AreEqual(second, associatedSimple.Id);
        Assert.IsNull(service.Rows<Acme_Project>().Single().Acme_AccountId);
        Assert.HasCount(3, all.Entities);
        Assert.HasCount(3, allSimple.Entities);
        Assert.AreEqual(UserId, whoAmI.UserId);
        Assert.AreEqual(UserId, whoAmISimple.UserId);
        Assert.AreEqual(returned.Id, service.Rows<Account>().Single().Id);
        Assert.AreEqual(17, service.Diagnostics.TotalRoundtrips);
    }

    [TestMethod]
    public async Task AsyncFault_IsReportedThroughTask()
    {
        var service = NewService();

        var task = ((IOrganizationServiceAsync2)service).DeleteAsync(Account.EntityLogicalName, Guid.NewGuid(), CancellationToken.None);

        Assert.IsTrue(task.IsFaulted);
        await Assert.ThrowsExactlyAsync<FaultException<OrganizationServiceFault>>(() => task);
    }

    [TestMethod]
    public void AsyncCancelled_DoesNothing()
    {
        var service = NewService();
        using var source = new CancellationTokenSource();
        source.Cancel();

        var task = ((IOrganizationServiceAsync2)service).CreateAsync(NewAccount("A"), source.Token);

        Assert.IsTrue(task.IsCanceled);
        Assert.IsEmpty(service.Rows<Account>());
        Assert.AreEqual(0, service.Diagnostics.TotalRoundtrips);
    }
}
