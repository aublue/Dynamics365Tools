// SPDX-License-Identifier: MIT

using System;
using System.Linq;
using Acme.Model;
using D365Tools.Testing.Data.Metadata;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Messages;
using Microsoft.Xrm.Sdk.Query;
using static D365Tools.Testing.Data.Tests.TestEnvironment;

namespace D365Tools.Testing.Data.Tests;

[TestClass]
public sealed class UpsertAndRelationshipTests
{
    private static readonly Relationship ProjectContacts = new(Acme_Project.Relationships.Acme_project_contact);
    private static readonly Relationship AccountProjects = new(Account.Relationships.Acme_account_acme_project);

    [TestMethod]
    public void Upsert_NewId_CreatesRowWithThatId()
    {
        var service = NewService();
        var account = NewAccount("A");

        var response = (UpsertResponse)service.Execute(new UpsertRequest { Target = account });

        Assert.IsTrue(response.RecordCreated);
        Assert.AreEqual(account.Id, response.Target.Id);
        Assert.AreEqual(Account.EntityLogicalName, response.Target.LogicalName);
        Assert.AreEqual("A", service.Rows<Account>().Single().Name);
    }

    [TestMethod]
    public void Upsert_ExistingId_UpdatesRow()
    {
        var service = NewService();
        var account = NewAccount("A", 2);
        service.Seed(account);

        var response = (UpsertResponse)service.Execute(new UpsertRequest { Target = new Account { Id = account.Id, Name = "B" } });

        Assert.IsFalse(response.RecordCreated);
        Assert.AreEqual(account.Id, response.Target.Id);
        var row = service.Rows<Account>().Single();
        Assert.AreEqual("B", row.Name);
        Assert.AreEqual(2, row.NumberOfEmployees);
    }

    [TestMethod]
    public void Upsert_NewAlternateKey_CreatesRowWithKeyValues()
    {
        var service = NewService();
        var target = new Entity(Acme_Project.EntityLogicalName, new KeyAttributeCollection { { Acme_Project.Fields.Acme_Number, "P-1" } });
        target[Acme_Project.Fields.Acme_Name] = "Alpha";

        var response = (UpsertResponse)service.Execute(new UpsertRequest { Target = target });

        Assert.IsTrue(response.RecordCreated);
        var row = service.Rows<Acme_Project>().Single();
        Assert.AreEqual(response.Target.Id, row.Id);
        Assert.AreEqual("P-1", row.Acme_Number);
        Assert.AreEqual("Alpha", row.Acme_Name);
    }

    [TestMethod]
    public void Upsert_ExistingAlternateKey_UpdatesRow()
    {
        var service = NewService();
        var project = new Acme_Project { Id = Guid.NewGuid(), Acme_Number = "P-1", Acme_Name = "old" };
        service.Seed(project);
        var target = new Entity(Acme_Project.EntityLogicalName, new KeyAttributeCollection { { Acme_Project.Fields.Acme_Number, "P-1" } });
        target[Acme_Project.Fields.Acme_Name] = "new";

        var response = (UpsertResponse)service.Execute(new UpsertRequest { Target = target });

        Assert.IsFalse(response.RecordCreated);
        Assert.AreEqual(project.Id, response.Target.Id);
        Assert.AreEqual("new", service.Rows<Acme_Project>().Single().Acme_Name);
    }

    [TestMethod]
    public void Upsert_WithoutIdOrKey_Creates()
    {
        var service = NewService();

        var response = (UpsertResponse)service.Execute(new UpsertRequest { Target = new Account { Name = "A" } });

        Assert.IsTrue(response.RecordCreated);
        Assert.HasCount(1, service.Rows<Account>());
    }

    [TestMethod]
    public void AssociateManyToMany_CreatesIntersectRowsThatQueriesCanJoin()
    {
        var service = ServiceWithRelationships();
        var project = new Acme_Project { Id = Guid.NewGuid(), Acme_Name = "P" };
        var first = new Contact { Id = Guid.NewGuid(), LastName = "First" };
        var second = new Contact { Id = Guid.NewGuid(), LastName = "Second" };
        service.Seed(project, first, second);

        service.Associate(Acme_Project.EntityLogicalName, project.Id, ProjectContacts, [first.ToEntityReference(), second.ToEntityReference()]);

        var links = service.Rows(Acme_Project.Relationships.Acme_project_contact);
        Assert.HasCount(2, links);
        Assert.AreEqual(project.Id, links[0].GetAttributeValue<Guid>(Acme_Project.PrimaryIdAttribute));
        Assert.AreEqual(first.Id, links[0].GetAttributeValue<Guid>(Contact.PrimaryIdAttribute));
        Assert.AreEqual(links[0].Id, links[0].GetAttributeValue<Guid>(Acme_Project.Relationships.Acme_project_contact + "id"));
        Assert.AreEqual(second.Id, links[1].GetAttributeValue<Guid>(Contact.PrimaryIdAttribute));
    }

    [TestMethod]
    public void AssociateManyToMany_FromOtherSide_OrientsColumns()
    {
        var service = ServiceWithRelationships();
        var project = new Acme_Project { Id = Guid.NewGuid() };
        var contact = new Contact { Id = Guid.NewGuid() };
        service.Seed(project, contact);

        service.Associate(Contact.EntityLogicalName, contact.Id, ProjectContacts, [project.ToEntityReference()]);

        var link = service.Rows(Acme_Project.Relationships.Acme_project_contact).Single();
        Assert.AreEqual(project.Id, link.GetAttributeValue<Guid>(Acme_Project.PrimaryIdAttribute));
        Assert.AreEqual(contact.Id, link.GetAttributeValue<Guid>(Contact.PrimaryIdAttribute));
    }

    [TestMethod]
    public void AssociateManyToMany_Twice_ReportsDuplicate()
    {
        var service = ServiceWithRelationships();
        var (project, contact) = SeedProjectAndContact(service);
        service.Associate(Acme_Project.EntityLogicalName, project.Id, ProjectContacts, [contact]);
        var other = new Contact { Id = Guid.NewGuid() };
        service.Seed(other);
        service.Associate(Acme_Project.EntityLogicalName, project.Id, ProjectContacts, [other.ToEntityReference()]);

        var fault = Fault(() => service.Associate(Contact.EntityLogicalName, contact.Id, ProjectContacts, [project]));

        Assert.AreEqual(DataverseErrorCodes.DuplicateRecord, fault.ErrorCode);
        Assert.AreEqual("Cannot insert duplicate key. The rows are already associated through 'acme_project_contact'.", fault.Message);
    }

    [TestMethod]
    public void AssociateManyToMany_MissingRow_ReportsNotFound()
    {
        var service = ServiceWithRelationships();
        var (project, _) = SeedProjectAndContact(service);

        Assert.AreEqual(DataverseErrorCodes.ObjectDoesNotExist, Fault(() =>
            service.Associate(Acme_Project.EntityLogicalName, project.Id, ProjectContacts, [new EntityReference(Contact.EntityLogicalName, Guid.NewGuid())])).ErrorCode);
        Assert.AreEqual(DataverseErrorCodes.ObjectDoesNotExist, Fault(() =>
            service.Associate(Acme_Project.EntityLogicalName, Guid.NewGuid(), ProjectContacts, [project])).ErrorCode);
    }

    [TestMethod]
    public void AssociateManyToMany_WrongTables_ReportsInvalidArgument()
    {
        var service = ServiceWithRelationships();
        var (project, _) = SeedProjectAndContact(service);
        var account = NewAccount("A");
        var other = new Acme_Project { Id = Guid.NewGuid() };
        service.Seed(account, other);

        var fault = Fault(() => service.Associate(Acme_Project.EntityLogicalName, project.Id, ProjectContacts, [account.ToEntityReference()]));
        var sameSide = Fault(() => service.Associate(Acme_Project.EntityLogicalName, project.Id, ProjectContacts, [other.ToEntityReference()]));

        Assert.AreEqual(DataverseErrorCodes.InvalidArgument, fault.ErrorCode);
        Assert.AreEqual("The relationship 'acme_project_contact' does not connect 'acme_project' and 'account'.", fault.Message);
        Assert.AreEqual(DataverseErrorCodes.InvalidArgument, sameSide.ErrorCode);
    }

    [TestMethod]
    public void DisassociateManyToMany_RemovesOnlyThatLink()
    {
        var service = ServiceWithRelationships();
        var (project, contact) = SeedProjectAndContact(service);
        var other = new Contact { Id = Guid.NewGuid() };
        service.Seed(other);
        service.Associate(Acme_Project.EntityLogicalName, project.Id, ProjectContacts, [contact, other.ToEntityReference()]);

        service.Disassociate(Contact.EntityLogicalName, contact.Id, ProjectContacts, [project]);

        Assert.AreEqual(other.Id, service.Rows(Acme_Project.Relationships.Acme_project_contact).Single().GetAttributeValue<Guid>(Contact.PrimaryIdAttribute));
    }

    [TestMethod]
    public void Delete_RemovesManyToManyLinksOfTheRow()
    {
        var service = ServiceWithRelationships();
        var (project, contact) = SeedProjectAndContact(service);
        var otherProject = new Acme_Project { Id = Guid.NewGuid() };
        var otherContact = new Contact { Id = Guid.NewGuid() };
        service.Seed(otherProject, otherContact);
        service.Associate(Acme_Project.EntityLogicalName, project.Id, ProjectContacts, [contact, otherContact.ToEntityReference()]);
        service.Associate(Acme_Project.EntityLogicalName, otherProject.Id, ProjectContacts, [otherContact.ToEntityReference()]);

        service.Delete(Contact.EntityLogicalName, contact.Id);
        Assert.HasCount(2, service.Rows(Acme_Project.Relationships.Acme_project_contact));
        service.Delete(Acme_Project.EntityLogicalName, otherProject.Id);

        var link = service.Rows(Acme_Project.Relationships.Acme_project_contact).Single();
        Assert.AreEqual(project.Id, link.GetAttributeValue<Guid>(Acme_Project.PrimaryIdAttribute));
        Assert.AreEqual(otherContact.Id, link.GetAttributeValue<Guid>(Contact.PrimaryIdAttribute));
    }

    [TestMethod]
    public void AssociateOneToMany_SetsLookupOfReferencingRows()
    {
        var service = ServiceWithRelationships();
        var account = NewAccount("A");
        var project = new Acme_Project { Id = Guid.NewGuid() };
        service.Seed(account, project);

        service.Associate(Account.EntityLogicalName, account.Id, AccountProjects, [project.ToEntityReference()]);

        var lookup = service.Rows<Acme_Project>().Single().Acme_AccountId;
        Assert.AreEqual(account.Id, lookup.Id);
        Assert.AreEqual(Account.EntityLogicalName, lookup.LogicalName);
    }

    [TestMethod]
    public void AssociateOneToMany_FromReferencingSide_SetsLookup()
    {
        var service = ServiceWithRelationships();
        var account = NewAccount("A");
        var project = new Acme_Project { Id = Guid.NewGuid() };
        service.Seed(account, project);

        service.Associate(Acme_Project.EntityLogicalName, project.Id, AccountProjects, [account.ToEntityReference()]);

        Assert.AreEqual(account.Id, service.Rows<Acme_Project>().Single().Acme_AccountId.Id);
    }

    [TestMethod]
    public void AssociateOneToMany_MissingReferencedRow_ReportsNotFound()
    {
        var service = ServiceWithRelationships();
        var project = new Acme_Project { Id = Guid.NewGuid() };
        service.Seed(project);

        Assert.AreEqual(DataverseErrorCodes.ObjectDoesNotExist, Fault(() =>
            service.Associate(Account.EntityLogicalName, Guid.NewGuid(), AccountProjects, [project.ToEntityReference()])).ErrorCode);
    }

    [TestMethod]
    public void AssociateOneToMany_WrongTables_ReportsInvalidArgument()
    {
        var service = ServiceWithRelationships();
        var account = NewAccount("A");
        var contact = new Contact { Id = Guid.NewGuid() };
        service.Seed(account, contact);

        var fault = Fault(() => service.Associate(Account.EntityLogicalName, account.Id, AccountProjects, [contact.ToEntityReference()]));
        var reversed = Fault(() => service.Associate(Acme_Project.EntityLogicalName, Guid.NewGuid(), AccountProjects, [contact.ToEntityReference()]));

        Assert.AreEqual("The relationship 'acme_account_acme_project' does not connect 'account' and 'contact'.", fault.Message);
        Assert.AreEqual(DataverseErrorCodes.InvalidArgument, reversed.ErrorCode);
    }

    [TestMethod]
    public void DisassociateOneToMany_ClearsLookup()
    {
        var service = ServiceWithRelationships();
        var account = NewAccount("A");
        var project = new Acme_Project { Id = Guid.NewGuid(), Acme_AccountId = account.ToEntityReference(), Acme_Name = "P" };
        service.Seed(account, project);

        service.Disassociate(Account.EntityLogicalName, account.Id, AccountProjects, [project.ToEntityReference()]);

        var row = service.Rows<Acme_Project>().Single();
        Assert.IsNull(row.Acme_AccountId);
        Assert.AreEqual("P", row.Acme_Name);
    }

    [TestMethod]
    public void Associate_UnregisteredRelationship_ReportsInvalidArgument()
    {
        var service = NewService();

        var fault = Fault(() => service.Associate(Account.EntityLogicalName, Guid.NewGuid(), new Relationship("unknown_rel"), []));
        var disassociate = Fault(() => service.Disassociate(Account.EntityLogicalName, Guid.NewGuid(), new Relationship("unknown_rel"), []));

        Assert.AreEqual(DataverseErrorCodes.InvalidArgument, fault.ErrorCode);
        StringAssert.StartsWith(fault.Message, "The relationship 'unknown_rel' is not registered.");
        Assert.AreEqual(fault.Message, disassociate.Message);
    }

    [TestMethod]
    public void Associate_IsQueryableThroughIntersectLink()
    {
        var service = ServiceWithRelationships();
        var (project, contact) = SeedProjectAndContact(service);
        service.Seed(new Contact { Id = Guid.NewGuid(), LastName = "Unlinked" });
        service.Associate(Acme_Project.EntityLogicalName, project.Id, ProjectContacts, [contact]);
        var query = new QueryExpression(Contact.EntityLogicalName) { ColumnSet = new ColumnSet(Contact.Fields.LastName) };
        var link = query.AddLink(Acme_Project.Relationships.Acme_project_contact, Contact.PrimaryIdAttribute, Contact.PrimaryIdAttribute);
        link.LinkCriteria.AddCondition(Acme_Project.PrimaryIdAttribute, ConditionOperator.Equal, project.Id);

        var result = service.RetrieveMultiple(query);

        Assert.AreEqual(contact.Id, result.Entities.Single().Id);
    }

    private static (EntityReference Project, EntityReference Contact) SeedProjectAndContact(InMemoryOrganizationService service)
    {
        var project = new Acme_Project { Id = Guid.NewGuid(), Acme_Name = "P" };
        var contact = new Contact { Id = Guid.NewGuid(), LastName = "Linked" };
        service.Seed(project, contact);
        return (project.ToEntityReference(), contact.ToEntityReference());
    }

    private static InMemoryOrganizationService ServiceWithRelationships()
    {
        var service = NewService();
        service.Metadata
            .AddRelationship(RelationshipDefinition.ManyToMany(
                Acme_Project.Relationships.Acme_project_contact,
                Acme_Project.Relationships.Acme_project_contact,
                Acme_Project.EntityLogicalName,
                Acme_Project.PrimaryIdAttribute,
                Contact.EntityLogicalName,
                Contact.PrimaryIdAttribute))
            .AddRelationship(RelationshipDefinition.OneToMany(
                Account.Relationships.Acme_account_acme_project, Account.EntityLogicalName, Acme_Project.EntityLogicalName, Acme_Project.Fields.Acme_AccountId));
        return service;
    }
}
