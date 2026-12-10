// SPDX-License-Identifier: MIT

using System;
using System.Linq;
using Acme.Model;
using D365Tools.Testing.Data.Metadata;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;
using static D365Tools.Testing.Data.Tests.TestEnvironment;

namespace D365Tools.Testing.Data.Tests;

[TestClass]
public sealed class MetadataTests
{
    [TestMethod]
    public void FromEarlyBound_ReadsNamePrimaryIdAndColumnTypes()
    {
        var table = TableDefinition.FromEarlyBound<Account>();

        Assert.AreEqual(Account.EntityLogicalName, table.LogicalName);
        Assert.AreEqual(Account.PrimaryIdAttribute, table.PrimaryIdAttribute);
        Assert.AreEqual(typeof(Guid), table.Attributes[Account.Fields.AccountId]);
        Assert.AreEqual(typeof(string), table.Attributes[Account.Fields.Name]);
        Assert.AreEqual(typeof(int), table.Attributes[Account.Fields.NumberOfEmployees]);
        Assert.AreEqual(typeof(OptionSetValue), table.Attributes[Account.Fields.IndustryCode]);
        Assert.AreEqual(typeof(EntityReference), table.Attributes[Account.Fields.OwnerId]);
        Assert.HasCount(18, table.Attributes);
    }

    [TestMethod]
    public void FromEarlyBound_WithoutPrimaryIdConstant_UsesTableNameWithId()
    {
        var table = TableDefinition.FromEarlyBound<MinimalRow>();

        Assert.AreEqual("minimal", table.LogicalName);
        Assert.AreEqual("minimalid", table.PrimaryIdAttribute);
        Assert.HasCount(1, table.Attributes);
    }

    [TestMethod]
    public void FromEarlyBound_PrimaryIdConstant_IsUsedForIdsAndRows()
    {
        var service = NewService();
        service.Metadata.AddTable<CustomKeyRow>();

        var id = service.Create(new CustomKeyRow());

        Assert.AreEqual(CustomKeyRow.PrimaryIdAttribute, service.Metadata.Tables["customkey"].PrimaryIdAttribute);
        Assert.AreEqual(id, service.Rows("customkey").Single().GetAttributeValue<Guid>(CustomKeyRow.PrimaryIdAttribute));
    }

    [TestMethod]
    public void RegisteredTable_UnknownColumn_ReportsQueryBuilderNoAttribute()
    {
        var service = NewService();
        service.Metadata.AddTable<Account>();
        var account = new Account { Name = "A" };
        account["notacolumn"] = 1;

        var fault = Fault(() => service.Create(account));

        Assert.AreEqual(DataverseErrorCodes.QueryBuilderNoAttribute, fault.ErrorCode);
        Assert.AreEqual("'account' entity doesn't contain attribute with Name = 'notacolumn'.", fault.Message);
    }

    [TestMethod]
    public void RegisteredTable_WrongValueType_ReportsInvalidArgument()
    {
        var service = NewService();
        service.Metadata.AddTable<Account>();
        var account = new Account();
        account[Account.Fields.NumberOfEmployees] = "many";

        var fault = Fault(() => service.Create(account));

        Assert.AreEqual(DataverseErrorCodes.InvalidArgument, fault.ErrorCode);
        Assert.AreEqual("Incorrect type of attribute value for 'account.numberofemployees': expected Int32, got String.", fault.Message);
    }

    [TestMethod]
    public void RegisteredTable_NullValue_IsAccepted()
    {
        var service = NewService();
        service.Metadata.AddTable<Account>();

        service.Create(new Account { Name = null });

        Assert.HasCount(1, service.Rows<Account>());
    }

    [TestMethod]
    public void RegisteredTable_Update_IsValidated()
    {
        var service = NewService();
        service.Metadata.AddTable<Account>();
        var account = NewAccount("A");
        service.Seed(account);
        var change = new Entity(Account.EntityLogicalName, account.Id);
        change[Account.Fields.Name] = 5;

        Assert.AreEqual(DataverseErrorCodes.InvalidArgument, Fault(() => service.Update(change)).ErrorCode);
    }

    [TestMethod]
    public void RegisteredTable_DefaultsOnlyDeclaredSystemColumns()
    {
        var service = NewService();
        service.Metadata.AddTable<Account>();

        service.Create(new Account());

        var row = service.Rows(Account.EntityLogicalName).Single();
        Assert.IsTrue(row.Contains(Account.Fields.CreatedOn));
        Assert.IsTrue(row.Contains(Account.Fields.OwnerId));
        Assert.IsFalse(row.Contains("modifiedon"));
        Assert.IsFalse(row.Contains("createdby"));
    }

    [TestMethod]
    public void RegisteredTable_RetrieveUnknownColumn_ReportsQueryBuilderNoAttribute()
    {
        var service = NewService();
        service.Metadata.AddTable<Account>();
        var account = NewAccount("A");
        service.Seed(account);

        var fault = Fault(() => service.Retrieve(Account.EntityLogicalName, account.Id, new ColumnSet("nope")));

        Assert.AreEqual(DataverseErrorCodes.QueryBuilderNoAttribute, fault.ErrorCode);
    }

    [TestMethod]
    public void RequireRegisteredTables_UnknownTable_ReportsQueryBuilderNoEntity()
    {
        var service = NewService();
        service.Metadata.RequireRegisteredTables = true;
        service.Metadata.AddTable<Account>();

        var fault = Fault(() => service.Create(new Contact()));

        Assert.AreEqual(DataverseErrorCodes.QueryBuilderNoEntity, fault.ErrorCode);
        Assert.AreEqual("Could not find a table with the logical name 'contact'.", fault.Message);
        service.Create(new Account());
    }

    [TestMethod]
    public void RequireRegisteredTables_RetrieveOfUnknownTable_ReportsQueryBuilderNoEntity()
    {
        var service = NewService();
        service.Metadata.RequireRegisteredTables = true;

        Assert.AreEqual(DataverseErrorCodes.QueryBuilderNoEntity, Fault(() => service.Retrieve(Contact.EntityLogicalName, Guid.NewGuid(), new ColumnSet())).ErrorCode);
    }

    [TestMethod]
    public void AlternateKey_DuplicateOnCreate_ReportsDuplicateRecordEntityKey()
    {
        var service = ServiceWithProjectKeys();
        var account = new EntityReference(Account.EntityLogicalName, Guid.NewGuid());
        service.Create(new Acme_Project { Acme_Number = "P-1", Acme_AccountId = account });

        var fault = Fault(() => service.Create(new Acme_Project { Acme_Number = "P-1" }));

        Assert.AreEqual(DataverseErrorCodes.DuplicateRecordEntityKey, fault.ErrorCode);
        Assert.AreEqual("A record that has the attribute values of the entity key 'acme_projectnumber' already exists in table 'acme_project'.", fault.Message);
    }

    [TestMethod]
    public void AlternateKey_CompositeKeyNeedsAllValuesEqual()
    {
        var service = NewService();
        service.Metadata.AddTable(TableDefinition.FromEarlyBound<Acme_Project>()
            .WithAlternateKey(Acme_Project.Keys.Acme_AccountNumber, Acme_Project.Fields.Acme_AccountId, Acme_Project.Fields.Acme_Number));
        var first = new EntityReference(Account.EntityLogicalName, Guid.NewGuid());
        var second = new EntityReference(Account.EntityLogicalName, Guid.NewGuid());
        service.Create(new Acme_Project { Acme_Number = "P-1", Acme_AccountId = first });

        service.Create(new Acme_Project { Acme_Number = "P-1", Acme_AccountId = second });
        service.Create(new Acme_Project { Acme_Number = "P-1" });
        service.Create(new Acme_Project { Acme_Number = "P-1" });

        Assert.AreEqual(DataverseErrorCodes.DuplicateRecordEntityKey, Fault(() => service.Create(new Acme_Project { Acme_Number = "P-1", Acme_AccountId = second })).ErrorCode);
    }

    [TestMethod]
    public void AlternateKey_UpdateToTakenValue_ReportsDuplicate_ButOwnValueIsFine()
    {
        var service = ServiceWithProjectKeys();
        var project = new Acme_Project { Id = Guid.NewGuid(), Acme_Number = "P-2" };
        service.Seed(new Acme_Project { Acme_Number = "P-1" }, project);

        service.Update(new Acme_Project { Id = project.Id, Acme_Number = "P-2", Acme_Name = "same key" });

        Assert.AreEqual(DataverseErrorCodes.DuplicateRecordEntityKey, Fault(() => service.Update(new Acme_Project { Id = project.Id, Acme_Number = "P-1" })).ErrorCode);
    }

    [TestMethod]
    public void Tables_ListsRegistrations()
    {
        var registry = new MetadataRegistry().AddTable<Account>().AddTable(new TableDefinition("x", "xid").WithAttribute("a", typeof(int)));

        CollectionAssert.AreEquivalent(new[] { "account", "x" }, registry.Tables.Keys.ToArray());
        Assert.AreEqual(typeof(int), registry.Tables["x"].Attributes["a"]);
    }

    private static InMemoryOrganizationService ServiceWithProjectKeys()
    {
        var service = NewService();
        service.Metadata.AddTable(TableDefinition.FromEarlyBound<Acme_Project>()
            .WithAlternateKey(Acme_Project.Keys.Acme_ProjectNumber, Acme_Project.Fields.Acme_Number));
        return service;
    }

    public sealed class CustomKeyRow : Entity
    {
        public const string PrimaryIdAttribute = "custom_key";

        public CustomKeyRow()
            : base("customkey")
        {
        }
    }

    public sealed class MinimalRow : Entity
    {
        public MinimalRow()
            : base("minimal")
        {
        }
    }
}
