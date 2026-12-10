// SPDX-License-Identifier: MIT

using System;
using System.Linq;
using Acme.Model;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Messages;
using Microsoft.Xrm.Sdk.Query;
using static D365Tools.Testing.Data.Tests.TestEnvironment;

namespace D365Tools.Testing.Data.Tests;

/// <summary>Details of Dataverse behaviour that the main scenario tests do not pin down.</summary>
[TestClass]
public sealed class BehaviourDetailTests
{
    [TestMethod]
    public void Create_IgnoresGivenSystemColumns()
    {
        var service = NewService();
        var account = new Account();
        account["createdon"] = Now.AddYears(-1);
        account["modifiedon"] = Now.AddYears(-1);
        account["createdby"] = new EntityReference("systemuser", Guid.NewGuid());
        account["modifiedby"] = new EntityReference("systemuser", Guid.NewGuid());

        service.Create(account);

        var row = service.Rows(Account.EntityLogicalName).Single();
        Assert.AreEqual(Now, row["createdon"]);
        Assert.AreEqual(Now, row["modifiedon"]);
        Assert.AreEqual(UserId, row.GetAttributeValue<EntityReference>("createdby").Id);
        Assert.AreEqual(UserId, row.GetAttributeValue<EntityReference>("modifiedby").Id);
    }

    [TestMethod]
    public void Update_SetsModifiedByToCallingUser()
    {
        var service = NewService();
        var account = NewAccount("A");
        service.Seed(account);
        var otherUser = Guid.NewGuid();
        service.Options.UserId = otherUser;

        service.Update(new Account { Id = account.Id, Name = "B" });

        var row = service.Rows(Account.EntityLogicalName).Single();
        Assert.AreEqual(otherUser, row.GetAttributeValue<EntityReference>("modifiedby").Id);
        Assert.AreEqual("systemuser", row.GetAttributeValue<EntityReference>("modifiedby").LogicalName);
        Assert.AreEqual(UserId, row.GetAttributeValue<EntityReference>("createdby").Id);
    }

    [TestMethod]
    public void Rows_KeepCreationOrderAfterDeletes()
    {
        var service = NewService();
        var first = NewAccount("first");
        service.Seed(first, NewAccount("second"));
        service.Delete(Account.EntityLogicalName, first.Id);

        service.Create(NewAccount("third"));

        CollectionAssert.AreEqual(new[] { "second", "third" }, service.Rows<Account>().Select(row => row.Name).ToArray());
    }

    [TestMethod]
    public void Upsert_WithoutIdOrKey_CreatesEvenWhenRowsExist()
    {
        var service = NewService();
        service.Seed(NewAccount("existing"));

        var response = (UpsertResponse)service.Execute(new UpsertRequest { Target = new Account { Name = "new" } });

        Assert.IsTrue(response.RecordCreated);
        CollectionAssert.AreEqual(new[] { "existing", "new" }, service.Rows<Account>().Select(row => row.Name).ToArray());
    }

    [TestMethod]
    public void CompositeAlternateKey_NeedsAllValuesToMatch()
    {
        var service = NewService();
        var account = new EntityReference(Account.EntityLogicalName, Guid.NewGuid());
        service.Seed(new Acme_Project { Acme_Number = "P-1", Acme_AccountId = account });

        var fault = Fault(() => service.Execute(new RetrieveRequest
        {
            Target = Acme_Project.ReferenceByAcme_AccountNumber(new EntityReference(Account.EntityLogicalName, Guid.NewGuid()), "P-1"),
            ColumnSet = new ColumnSet(),
        }));
        var found = (RetrieveResponse)service.Execute(new RetrieveRequest
        {
            Target = Acme_Project.ReferenceByAcme_AccountNumber(account, "P-1"),
            ColumnSet = new ColumnSet(Acme_Project.Fields.Acme_Number),
        });

        Assert.AreEqual(DataverseErrorCodes.ObjectDoesNotExist, fault.ErrorCode);
        StringAssert.EndsWith(fault.Message, ", acme_number=P-1)");
        Assert.AreEqual("P-1", found.Entity.ToEntity<Acme_Project>().Acme_Number);
    }

    [TestMethod]
    public void ExecuteMultiple_SeveralFaults_StillFaulted()
    {
        var service = NewService();
        var request = new ExecuteMultipleRequest
        {
            Settings = new ExecuteMultipleSettings { ContinueOnError = true },
            Requests =
            [
                new DeleteRequest { Target = new EntityReference(Account.EntityLogicalName, Guid.NewGuid()) },
                new DeleteRequest { Target = new EntityReference(Account.EntityLogicalName, Guid.NewGuid()) },
            ],
        };

        var response = (ExecuteMultipleResponse)service.Execute(request);

        Assert.IsTrue(response.IsFaulted);
        Assert.HasCount(2, response.Responses);
    }

    [TestMethod]
    public void CustomHandler_ReceivesTheSameTypedRequestInstance()
    {
        var service = NewService();
        Acme_CalculateScoreRequest? received = null;
        service.RegisterRequestHandler<Acme_CalculateScoreRequest>(request =>
        {
            received = request;
            return new Acme_CalculateScoreResponse();
        });
        var sent = new Acme_CalculateScoreRequest();

        service.Execute(sent);

        Assert.AreSame(sent, received);
    }

    [TestMethod]
    public void Orders_NullsFirstAscendingAndLastDescending_StableAmongEquals()
    {
        var service = NewService();
        var rows = new[] { NewAccount("n1"), NewAccount("ten", 10), NewAccount("n2"), NewAccount("five", 5), NewAccount("n3") };
        service.Seed(rows);
        var ascending = new QueryExpression(Account.EntityLogicalName) { ColumnSet = new ColumnSet(Account.Fields.Name) };
        ascending.AddOrder(Account.Fields.NumberOfEmployees, OrderType.Ascending);
        var descending = new QueryExpression(Account.EntityLogicalName) { ColumnSet = new ColumnSet(Account.Fields.Name) };
        descending.AddOrder(Account.Fields.NumberOfEmployees, OrderType.Descending);

        CollectionAssert.AreEqual(new[] { "n1", "n2", "n3", "five", "ten" }, Names(service.RetrieveMultiple(ascending)));
        CollectionAssert.AreEqual(new[] { "ten", "five", "n1", "n2", "n3" }, Names(service.RetrieveMultiple(descending)));
    }

    [TestMethod]
    public void AllColumns_OnMainAndLink_WarnsForBoth()
    {
        var service = NewService();
        var query = new QueryExpression(Account.EntityLogicalName) { ColumnSet = new ColumnSet(true) };
        query.AddLink(Contact.EntityLogicalName, Account.Fields.PrimaryContactId, Contact.Fields.ContactId, JoinOperator.LeftOuter).Columns = new ColumnSet(true);

        service.RetrieveMultiple(query);

        Assert.HasCount(2, service.Diagnostics.Warnings);
        StringAssert.Contains(service.Diagnostics.Warnings[0], "'account'");
        StringAssert.Contains(service.Diagnostics.Warnings[1], "'contact'");
    }

    [TestMethod]
    [DataRow(Account.Fields.Name, ConditionOperator.Like, "eta", new string[0])]
    [DataRow(Account.Fields.Name, ConditionOperator.Like, "al", new string[0])]
    [DataRow(Account.Fields.Name, ConditionOperator.Equal, 5, new string[0])]
    [DataRow(Account.Fields.Revenue, ConditionOperator.GreaterThan, 150, new[] { "beta" })]
    [DataRow(Account.Fields.Address1_Latitude, ConditionOperator.GreaterThan, 1, new[] { "Alpha" })]
    [DataRow(Account.Fields.VersionNumber, ConditionOperator.Equal, 7, new[] { "beta" })]
    [DataRow(Account.Fields.NumberOfEmployees, ConditionOperator.Equal, 3.0, new[] { "Alpha" })]
    public void ComparisonDetails(string attribute, ConditionOperator op, object value, string[] expected)
    {
        var service = NewService();
        var alpha = new Account { Name = "Alpha", Revenue = new Money(100m), Address1_Latitude = 1.5, NumberOfEmployees = 3 };
        var beta = new Account { Name = "beta", Revenue = new Money(200m), Address1_Latitude = 0.5 };
        beta[Account.Fields.VersionNumber] = 7L;
        service.Seed(alpha, beta);
        var query = new QueryExpression(Account.EntityLogicalName) { ColumnSet = new ColumnSet(Account.Fields.Name) };
        query.Criteria.AddCondition(attribute, op, value);

        CollectionAssert.AreEqual(expected, Names(service.RetrieveMultiple(query)));
    }

    [TestMethod]
    [DataRow("<fetch />")]
    [DataRow("""<fetch><entity name="account" /><entity name="contact" /></fetch>""")]
    public void Fetch_NeedsExactlyOneEntity(string fetchXml)
    {
        var exception = Assert.ThrowsExactly<NotSupportedException>(() => NewService().RetrieveMultiple(new FetchExpression(fetchXml)));

        StringAssert.StartsWith(exception.Message, "FetchXml without exactly one <entity> element is not supported");
    }

    [TestMethod]
    public void Fetch_NumericTrueValues()
    {
        var service = NewService();
        service.Seed(NewAccount("A", 1), NewAccount("B", 2));

        var result = service.RetrieveMultiple(new FetchExpression(
            """<fetch returntotalrecordcount="1" count="5"><entity name="account"><attribute name="name" /><order attribute="numberofemployees" descending="1" /></entity></fetch>"""));

        CollectionAssert.AreEqual(new[] { "B", "A" }, Names(result));
        Assert.AreEqual(2, result.TotalRecordCount);
    }

    [TestMethod]
    public void Paging_CookieWithoutKeyOrUnknownRow_UsesPageNumber()
    {
        var service = NewService();
        service.Seed(Enumerable.Range(1, 5).Select(index => NewAccount("A" + index)).ToArray());
        var unknownRow = new QueryExpression(Account.EntityLogicalName) { ColumnSet = new ColumnSet(Account.Fields.Name) };
        unknownRow.PageInfo = new PagingInfo { Count = 2, PageNumber = 3, PagingCookie = $"<cookie page=\"2\"><accountid last=\"{Guid.NewGuid():B}\" /></cookie>" };
        var noKey = new QueryExpression(Account.EntityLogicalName) { ColumnSet = new ColumnSet(Account.Fields.Name) };
        noKey.PageInfo = new PagingInfo { Count = 2, PageNumber = 2, PagingCookie = "<cookie page=\"1\" />" };

        CollectionAssert.AreEqual(new[] { "A5" }, Names(service.RetrieveMultiple(unknownRow)));
        CollectionAssert.AreEqual(new[] { "A3", "A4" }, Names(service.RetrieveMultiple(noKey)));
    }

    private static string[] Names(EntityCollection result)
    {
        return result.Entities.Select(row => row.ToEntity<Account>().Name).ToArray();
    }
}
