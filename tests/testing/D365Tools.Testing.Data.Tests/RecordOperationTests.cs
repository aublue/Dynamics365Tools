// SPDX-License-Identifier: MIT

using System;
using System.Linq;
using Acme.Model;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;
using static D365Tools.Testing.Data.Tests.TestEnvironment;

namespace D365Tools.Testing.Data.Tests;

[TestClass]
public sealed class RecordOperationTests
{
    [TestMethod]
    public void Create_WithoutId_GeneratesIdAndSystemColumns()
    {
        var service = NewService();

        var id = service.Create(new Account { Name = "Contoso" });

        Assert.AreNotEqual(Guid.Empty, id);
        var row = service.Rows<Account>().Single();
        Assert.AreEqual(id, row.Id);
        Assert.AreEqual(id, row.AccountId);
        Assert.AreEqual("Contoso", row.Name);
        Assert.AreEqual(Now, row.CreatedOn);
        Assert.AreEqual(Now, row.GetAttributeValue<DateTime>("modifiedon"));
        Assert.AreEqual(UserId, row.OwnerId.Id);
        Assert.AreEqual("systemuser", row.OwnerId.LogicalName);
        Assert.AreEqual(UserId, row.GetAttributeValue<EntityReference>("createdby").Id);
        Assert.AreEqual(UserId, row.GetAttributeValue<EntityReference>("modifiedby").Id);
        Assert.AreEqual(Account_StateCode.Active, row.StateCode);
        Assert.AreEqual(Account_StatusCode.Active, row.StatusCode);
    }

    [TestMethod]
    public void Create_WithIdAndValues_KeepsGivenIdOwnerAndState()
    {
        var service = NewService();
        var owner = new EntityReference("team", Guid.NewGuid());
        var account = new Account { Id = Guid.NewGuid(), OwnerId = owner, StateCode = Account_StateCode.Inactive, StatusCode = Account_StatusCode.Inactive };

        var id = service.Create(account);

        var row = service.Rows<Account>().Single();
        Assert.AreEqual(account.Id, id);
        Assert.AreEqual(owner.Id, row.OwnerId.Id);
        Assert.AreEqual(Account_StateCode.Inactive, row.StateCode);
        Assert.AreEqual(Account_StatusCode.Inactive, row.StatusCode);
    }

    [TestMethod]
    public void Create_WithOnlyPrimaryIdColumn_UsesThatId()
    {
        var service = NewService();
        var id = Guid.NewGuid();
        var account = new Entity(Account.EntityLogicalName);
        account[Account.Fields.AccountId] = id;

        Assert.AreEqual(id, service.Create(account));
    }

    [TestMethod]
    public void Create_ExistingId_ReportsDuplicateRecord()
    {
        var service = NewService();
        var account = NewAccount("A");
        service.Seed(account);

        var fault = Fault(() => service.Create(account));

        Assert.AreEqual(DataverseErrorCodes.DuplicateRecord, fault.ErrorCode);
        StringAssert.Contains(fault.Message, account.Id.ToString());
    }

    [TestMethod]
    public void Create_DoesNotShareInstancesWithCaller()
    {
        var service = NewService();
        var reference = new EntityReference(Contact.EntityLogicalName, Guid.NewGuid()) { Name = "Primary" };
        var account = new Account { PrimaryContactId = reference, IndustryCodeRaw = new OptionSetValue(6), Revenue = new Money(5m), EntityImage = [1, 2] };

        service.Create(account);
        reference.Id = Guid.Empty;
        account.IndustryCodeRaw.Value = 1;
        account.Revenue.Value = 1m;
        account.EntityImage[0] = 9;

        var row = service.Rows<Account>().Single();
        Assert.AreNotEqual(Guid.Empty, row.PrimaryContactId.Id);
        Assert.AreEqual("Primary", row.PrimaryContactId.Name);
        Assert.AreEqual(Account_IndustryCode.Consulting, row.IndustryCode);
        Assert.AreEqual(5m, row.Revenue.Value);
        Assert.AreEqual(1, row.EntityImage[0]);
    }

    [TestMethod]
    public void Create_ChoicesColumn_IsCopied()
    {
        var service = NewService();
        var tags = new OptionSetValueCollection([new OptionSetValue(1), new OptionSetValue(2)]);
        service.Create(new Acme_Project { Acme_TagsRaw = tags });

        tags[0].Value = 7;

        var stored = service.Rows<Acme_Project>().Single().Acme_TagsRaw;
        CollectionAssert.AreEqual(new[] { 1, 2 }, stored.Select(option => option.Value).ToArray());
    }

    [TestMethod]
    public void Retrieve_ReturnsOnlyRequestedColumnsAndId()
    {
        var service = NewService();
        var account = new Account { Id = Guid.NewGuid(), Name = "A", AccountNumber = "N1", NumberOfEmployees = 3 };
        service.Seed(account);

        var row = service.Retrieve(Account.EntityLogicalName, account.Id, new ColumnSet(Account.Fields.Name, Account.Fields.Description)).ToEntity<Account>();

        Assert.AreEqual(account.Id, row.Id);
        Assert.AreEqual(account.Id, row.AccountId);
        Assert.AreEqual("A", row.Name);
        CollectionAssert.AreEquivalent(new[] { Account.Fields.AccountId, Account.Fields.Name }, row.Attributes.Keys.ToArray());
        Assert.IsEmpty(service.Diagnostics.Warnings);
    }

    [TestMethod]
    public void Retrieve_AllColumns_ReturnsEverythingAndWarns()
    {
        var service = NewService();
        var account = NewAccount("A", 4);
        service.Seed(account);

        var row = service.Retrieve(Account.EntityLogicalName, account.Id, new ColumnSet(true)).ToEntity<Account>();

        Assert.AreEqual(4, row.NumberOfEmployees);
        Assert.AreEqual(Now, row.CreatedOn);
        Assert.AreEqual("Retrieve of 'account' requests all columns; request only the columns you need.", service.Diagnostics.Warnings.Single());
    }

    [TestMethod]
    public void Retrieve_ReturnsCopy()
    {
        var service = NewService();
        var account = NewAccount("A");
        service.Seed(account);

        var first = service.Retrieve(Account.EntityLogicalName, account.Id, new ColumnSet(Account.Fields.Name));
        first[Account.Fields.Name] = "changed";

        Assert.AreEqual("A", service.Rows<Account>().Single().Name);
    }

    [TestMethod]
    public void Retrieve_WithoutColumnSet_ReturnsIdOnly()
    {
        var service = NewService();
        var account = NewAccount("A");
        service.Seed(account);

        var row = service.Execute(new Microsoft.Xrm.Sdk.Messages.RetrieveRequest { Target = account.ToEntityReference() });

        Assert.HasCount(1, ((Microsoft.Xrm.Sdk.Messages.RetrieveResponse)row).Entity.Attributes);
    }

    [TestMethod]
    public void Retrieve_Missing_ReportsNotFound()
    {
        var service = NewService();
        var id = Guid.NewGuid();

        var fault = Fault(() => service.Retrieve(Account.EntityLogicalName, id, new ColumnSet()));

        Assert.AreEqual(DataverseErrorCodes.ObjectDoesNotExist, fault.ErrorCode);
        Assert.AreEqual($"Entity 'account' With Id = {id} Does Not Exist", fault.Message);
    }

    [TestMethod]
    public void Retrieve_ByAlternateKey_FindsRow()
    {
        var service = NewService();
        var project = new Acme_Project { Id = Guid.NewGuid(), Acme_Number = "P-1" };
        service.Seed(new Acme_Project { Acme_Number = "P-0" }, project);

        var response = (Microsoft.Xrm.Sdk.Messages.RetrieveResponse)service.Execute(new Microsoft.Xrm.Sdk.Messages.RetrieveRequest
        {
            Target = Acme_Project.ReferenceByAcme_ProjectNumber("P-1"),
            ColumnSet = new ColumnSet(Acme_Project.Fields.Acme_Number),
        });

        Assert.AreEqual(project.Id, response.Entity.Id);
    }

    [TestMethod]
    public void Retrieve_ByUnknownAlternateKey_ReportsNotFound()
    {
        var service = NewService();

        var fault = Fault(() => service.Execute(new Microsoft.Xrm.Sdk.Messages.RetrieveRequest
        {
            Target = Acme_Project.ReferenceByAcme_ProjectNumber("P-9"),
            ColumnSet = new ColumnSet(),
        }));

        Assert.AreEqual(DataverseErrorCodes.ObjectDoesNotExist, fault.ErrorCode);
        Assert.AreEqual("A record with the specified key values does not exist in acme_project entity (acme_number=P-9)", fault.Message);
    }

    [TestMethod]
    public void Retrieve_WithoutIdOrKey_ReportsInvalidArgument()
    {
        var service = NewService();

        var fault = Fault(() => service.Retrieve(Account.EntityLogicalName, Guid.Empty, new ColumnSet()));

        Assert.AreEqual(DataverseErrorCodes.InvalidArgument, fault.ErrorCode);
        Assert.AreEqual("An id or an alternate key is required to identify a row of 'account'.", fault.Message);
    }

    [TestMethod]
    public void Update_ChangesOnlyGivenColumns()
    {
        var service = NewService();
        var account = NewAccount("A", 3);
        service.Seed(account);
        var later = Now.AddHours(1);
        service.Options.UtcNow = () => later;

        service.Update(new Account { Id = account.Id, Name = "B", Description = null });

        var row = service.Rows<Account>().Single();
        Assert.AreEqual("B", row.Name);
        Assert.AreEqual(3, row.NumberOfEmployees);
        Assert.AreEqual(Now, row.CreatedOn);
        Assert.AreEqual(later, row.GetAttributeValue<DateTime>("modifiedon"));
        Assert.AreEqual(account.Id, row.AccountId);
    }

    [TestMethod]
    public void Update_StateAndStatus_ChangesState()
    {
        var service = NewService();
        var account = NewAccount("A");
        service.Seed(account);

        service.Update(new Account { Id = account.Id, StateCode = Account_StateCode.Inactive, StatusCode = Account_StatusCode.Inactive });

        var row = service.Rows<Account>().Single();
        Assert.AreEqual(Account_StateCode.Inactive, row.StateCode);
        Assert.AreEqual(Account_StatusCode.Inactive, row.StatusCode);
    }

    [TestMethod]
    public void Update_KeepsCreationOrder()
    {
        var service = NewService();
        var first = NewAccount("first");
        service.Seed(first, NewAccount("second"));

        service.Update(new Account { Id = first.Id, Name = "first changed" });

        CollectionAssert.AreEqual(new[] { "first changed", "second" }, service.Rows<Account>().Select(row => row.Name).ToArray());
    }

    [TestMethod]
    public void Update_Missing_ReportsNotFound()
    {
        var service = NewService();

        var fault = Fault(() => service.Update(NewAccount("A")));

        Assert.AreEqual(DataverseErrorCodes.ObjectDoesNotExist, fault.ErrorCode);
    }

    [TestMethod]
    public void Update_ByAlternateKey_UpdatesRow()
    {
        var service = NewService();
        service.Seed(new Acme_Project { Acme_Number = "P-1", Acme_Name = "old" });
        var change = new Entity(Acme_Project.EntityLogicalName, new KeyAttributeCollection { { Acme_Project.Fields.Acme_Number, "P-1" } });
        change[Acme_Project.Fields.Acme_Name] = "new";

        service.Update(change);

        Assert.AreEqual("new", service.Rows<Acme_Project>().Single().Acme_Name);
    }

    [TestMethod]
    public void Delete_RemovesRow()
    {
        var service = NewService();
        var account = NewAccount("A");
        var other = NewAccount("B");
        service.Seed(account, other);

        service.Delete(Account.EntityLogicalName, account.Id);

        Assert.AreEqual(other.Id, service.Rows<Account>().Single().Id);
    }

    [TestMethod]
    public void Delete_Missing_ReportsNotFound()
    {
        var service = NewService();

        Assert.AreEqual(DataverseErrorCodes.ObjectDoesNotExist, Fault(() => service.Delete(Account.EntityLogicalName, Guid.NewGuid())).ErrorCode);
    }

    [TestMethod]
    public void Rows_OfUnknownTable_IsEmpty()
    {
        Assert.IsEmpty(NewService().Rows(Contact.EntityLogicalName));
    }

    [TestMethod]
    public void Rows_ReturnsCopies()
    {
        var service = NewService();
        service.Seed(NewAccount("A"));

        service.Rows(Account.EntityLogicalName)[0][Account.Fields.Name] = "changed";

        Assert.AreEqual("A", service.Rows<Account>().Single().Name);
    }

    [TestMethod]
    public void DefaultOptions_UseRandomIdentityAndUtcClock()
    {
        var first = new InMemoryOrganizationService();
        var second = new InMemoryOrganizationService();
        var before = DateTime.UtcNow;

        var created = first.Create(new Account());

        Assert.AreNotEqual(Guid.Empty, created);
        Assert.AreNotEqual(first.Options.UserId, second.Options.UserId);
        Assert.AreNotEqual(Guid.Empty, first.Options.BusinessUnitId);
        Assert.AreNotEqual(Guid.Empty, first.Options.OrganizationId);
        var createdOn = first.Rows<Account>().Single().CreatedOn!.Value;
        Assert.AreEqual(DateTimeKind.Utc, createdOn.Kind);
        Assert.IsTrue(createdOn >= before && createdOn <= DateTime.UtcNow);
    }
}
