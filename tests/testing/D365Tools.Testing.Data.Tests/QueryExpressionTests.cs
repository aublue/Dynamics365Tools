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
public sealed class QueryExpressionTests
{
    private static readonly DateTime Day = new(2026, 5, 1, 0, 0, 0, DateTimeKind.Utc);

    private InMemoryOrganizationService _service = null!;
    private Account _alpha = null!;
    private Account _beta = null!;
    private Account _gamma = null!;
    private Account _empty = null!;
    private Contact _anna = null!;

    [TestInitialize]
    public void Arrange()
    {
        _service = NewService();
        _anna = new Contact { Id = Guid.NewGuid(), FirstName = "Anna", LastName = "Berg", BirthDate = Day };
        _alpha = new Account { Id = Guid.NewGuid(), Name = "Alpha", NumberOfEmployees = 10, Revenue = new Money(100m), IndustryCode = Account_IndustryCode.Accounting, PrimaryContactId = _anna.ToEntityReference(), DoNotEMail = true, Address1_Latitude = 1.5 };
        _beta = new Account { Id = Guid.NewGuid(), Name = "beta", NumberOfEmployees = 20, Revenue = new Money(200m), IndustryCode = Account_IndustryCode.Consulting, DoNotEMail = false };
        _gamma = new Account { Id = Guid.NewGuid(), Name = "Gamma", NumberOfEmployees = 30, Revenue = new Money(300m) };
        _empty = new Account { Id = Guid.NewGuid() };
        _service.Seed(_anna, _alpha, _beta, _gamma, _empty);
    }

    [TestMethod]
    public void NoCriteria_ReturnsAllRowsInCreationOrderWithRequestedColumns()
    {
        var result = Run(Query());

        CollectionAssert.AreEqual(new[] { _alpha.Id, _beta.Id, _gamma.Id, _empty.Id }, Ids(result));
        Assert.AreEqual(Account.EntityLogicalName, result.EntityName);
        Assert.IsFalse(result.MoreRecords);
        Assert.IsNull(result.PagingCookie);
        Assert.AreEqual(-1, result.TotalRecordCount);
        CollectionAssert.AreEquivalent(new[] { Account.Fields.AccountId, Account.Fields.Name }, result.Entities[0].Attributes.Keys.ToArray());
        Assert.AreEqual("Alpha", result.Entities[0].ToEntity<Account>().Name);
        Assert.IsEmpty(_service.Diagnostics.Warnings);
    }

    [TestMethod]
    public void AllColumns_ReturnsAllAndWarns()
    {
        var query = new QueryExpression(Account.EntityLogicalName) { ColumnSet = new ColumnSet(true) };

        var result = Run(query);

        Assert.AreEqual(10, result.Entities[0].ToEntity<Account>().NumberOfEmployees);
        Assert.AreEqual("RetrieveMultiple of 'account' requests all columns; request only the columns you need.", _service.Diagnostics.Warnings.Single());
    }

    [TestMethod]
    [DataRow(ConditionOperator.Equal, "alpha", new[] { "Alpha" })]
    [DataRow(ConditionOperator.NotEqual, "Alpha", new[] { "beta", "Gamma" })]
    [DataRow(ConditionOperator.GreaterThan, "beta", new[] { "Gamma" })]
    [DataRow(ConditionOperator.GreaterEqual, "beta", new[] { "beta", "Gamma" })]
    [DataRow(ConditionOperator.LessThan, "beta", new[] { "Alpha" })]
    [DataRow(ConditionOperator.LessEqual, "beta", new[] { "Alpha", "beta" })]
    [DataRow(ConditionOperator.Like, "%A", new[] { "Alpha", "beta", "Gamma" })]
    [DataRow(ConditionOperator.Like, "_eta", new[] { "beta" })]
    [DataRow(ConditionOperator.Like, "al%", new[] { "Alpha" })]
    [DataRow(ConditionOperator.Like, "a.%", new string[0])]
    public void TextConditions(ConditionOperator op, string value, string[] expected)
    {
        var query = Query();
        query.Criteria.AddCondition(Account.Fields.Name, op, value);

        CollectionAssert.AreEqual(expected, Names(Run(query)));
    }

    [TestMethod]
    [DataRow(ConditionOperator.Equal, new object[] { 20 }, new[] { "beta" })]
    [DataRow(ConditionOperator.GreaterThan, new object[] { 10 }, new[] { "beta", "Gamma" })]
    [DataRow(ConditionOperator.LessThan, new object[] { 30 }, new[] { "Alpha", "beta" })]
    [DataRow(ConditionOperator.Between, new object[] { 10, 20 }, new[] { "Alpha", "beta" })]
    [DataRow(ConditionOperator.Between, new object[] { 11, 30 }, new[] { "beta", "Gamma" })]
    [DataRow(ConditionOperator.In, new object[] { 10, 30 }, new[] { "Alpha", "Gamma" })]
    [DataRow(ConditionOperator.Equal, new object[] { 20L }, new[] { "beta" })]
    [DataRow(ConditionOperator.Equal, new object[] { "20" }, new[] { "beta" })]
    public void NumberConditions(ConditionOperator op, object[] values, string[] expected)
    {
        var query = Query();
        query.Criteria.AddCondition(Account.Fields.NumberOfEmployees, op, values);

        CollectionAssert.AreEqual(expected, Names(Run(query)));
    }

    [TestMethod]
    public void NullAndNotNull()
    {
        var isNull = Query();
        isNull.Criteria.AddCondition(Account.Fields.Name, ConditionOperator.Null);
        var notNull = Query();
        notNull.Criteria.AddCondition(Account.Fields.NumberOfEmployees, ConditionOperator.NotNull);

        CollectionAssert.AreEqual(new[] { _empty.Id }, Ids(Run(isNull)));
        CollectionAssert.AreEqual(new[] { _alpha.Id, _beta.Id, _gamma.Id }, Ids(Run(notNull)));
    }

    [TestMethod]
    public void SdkValueTypes_CompareByTheirValue()
    {
        CollectionAssert.AreEqual(new[] { "beta" }, Names(Run(Where(Account.Fields.Revenue, ConditionOperator.Equal, 200m))));
        CollectionAssert.AreEqual(new[] { "Gamma" }, Names(Run(Where(Account.Fields.Revenue, ConditionOperator.GreaterThan, new Money(200m)))));
        CollectionAssert.AreEqual(new[] { "beta" }, Names(Run(Where(Account.Fields.IndustryCode, ConditionOperator.Equal, (int)Account_IndustryCode.Consulting))));
        CollectionAssert.AreEqual(new[] { "beta" }, Names(Run(Where(Account.Fields.IndustryCode, ConditionOperator.Equal, Account_IndustryCode.Consulting))));
        CollectionAssert.AreEqual(new[] { "Alpha" }, Names(Run(Where(Account.Fields.PrimaryContactId, ConditionOperator.Equal, _anna.Id))));
        CollectionAssert.AreEqual(new[] { "Alpha" }, Names(Run(Where(Account.Fields.PrimaryContactId, ConditionOperator.Equal, _anna.ToEntityReference()))));
        CollectionAssert.AreEqual(new[] { "Alpha" }, Names(Run(Where(Account.Fields.DoNotEMail, ConditionOperator.Equal, true))));
        CollectionAssert.AreEqual(new[] { "Alpha" }, Names(Run(Where(Account.Fields.Address1_Latitude, ConditionOperator.GreaterThan, 1.25))));
        CollectionAssert.AreEqual(new[] { "Alpha" }, Names(Run(Where(Account.Fields.AccountId, ConditionOperator.Equal, _alpha.Id))));
    }

    [TestMethod]
    public void TextArguments_AreConvertedToTheColumnType()
    {
        CollectionAssert.AreEqual(new[] { "Alpha" }, Names(Run(Where(Account.Fields.PrimaryContactId, ConditionOperator.Equal, _anna.Id.ToString("B")))));
        CollectionAssert.AreEqual(new[] { "Alpha" }, Names(Run(Where(Account.Fields.DoNotEMail, ConditionOperator.Equal, "1"))));
        CollectionAssert.AreEqual(new[] { "beta" }, Names(Run(Where(Account.Fields.DoNotEMail, ConditionOperator.Equal, "0"))));
        CollectionAssert.AreEqual(new[] { "Alpha" }, Names(Run(Where(Account.Fields.DoNotEMail, ConditionOperator.Equal, "true"))));
        CollectionAssert.AreEqual(new[] { "beta" }, Names(Run(Where(Account.Fields.DoNotEMail, ConditionOperator.Equal, "false"))));
        CollectionAssert.AreEqual(new[] { "beta" }, Names(Run(Where(Account.Fields.Revenue, ConditionOperator.Equal, "200.0"))));
    }

    [TestMethod]
    public void DateConditions()
    {
        var onDay = new QueryExpression(Contact.EntityLogicalName) { ColumnSet = new ColumnSet(Contact.Fields.FirstName) };
        onDay.Criteria.AddCondition(Contact.Fields.BirthDate, ConditionOperator.Equal, "2026-05-01T00:00:00Z");
        var before = new QueryExpression(Contact.EntityLogicalName);
        before.Criteria.AddCondition(Contact.Fields.BirthDate, ConditionOperator.LessThan, Day.AddDays(1));
        var after = new QueryExpression(Contact.EntityLogicalName);
        after.Criteria.AddCondition(Contact.Fields.BirthDate, ConditionOperator.GreaterThan, "2026-05-01 01:00");

        Assert.HasCount(1, Run(onDay).Entities);
        Assert.HasCount(1, Run(before).Entities);
        Assert.IsEmpty(Run(after).Entities);
    }

    [TestMethod]
    public void InWithCollectionArgument_IsFlattened()
    {
        var query = Query();
        query.Criteria.Conditions.Add(new ConditionExpression(Account.Fields.Name, ConditionOperator.In, new[] { "Alpha", "Gamma" }));

        CollectionAssert.AreEqual(new[] { "Alpha", "Gamma" }, Names(Run(query)));
    }

    [TestMethod]
    public void OrAndNestedFilters()
    {
        var query = Query();
        query.Criteria.FilterOperator = LogicalOperator.Or;
        query.Criteria.AddCondition(Account.Fields.Name, ConditionOperator.Equal, "Alpha");
        var nested = query.Criteria.AddFilter(LogicalOperator.And);
        nested.AddCondition(Account.Fields.NumberOfEmployees, ConditionOperator.GreaterThan, 10);
        nested.AddCondition(Account.Fields.Name, ConditionOperator.Like, "G%");

        CollectionAssert.AreEqual(new[] { "Alpha", "Gamma" }, Names(Run(query)));
    }

    [TestMethod]
    public void AndFilter_NeedsAllConditions()
    {
        var query = Query();
        query.Criteria.AddCondition(Account.Fields.NumberOfEmployees, ConditionOperator.GreaterThan, 10);
        query.Criteria.AddCondition(Account.Fields.NumberOfEmployees, ConditionOperator.LessThan, 30);

        CollectionAssert.AreEqual(new[] { "beta" }, Names(Run(query)));
    }

    [TestMethod]
    public void EmptyOrFilter_DoesNotRestrict()
    {
        var query = Query();
        query.Criteria.FilterOperator = LogicalOperator.Or;

        Assert.HasCount(4, Run(query).Entities);
    }

    [TestMethod]
    public void Orders_SortWithNullsFirstAndDescending()
    {
        var ascending = Query();
        ascending.AddOrder(Account.Fields.NumberOfEmployees, OrderType.Ascending);
        var descending = Query();
        descending.AddOrder(Account.Fields.Name, OrderType.Descending);

        CollectionAssert.AreEqual(new[] { _empty.Id, _alpha.Id, _beta.Id, _gamma.Id }, Ids(Run(ascending)));
        CollectionAssert.AreEqual(new[] { _gamma.Id, _beta.Id, _alpha.Id, _empty.Id }, Ids(Run(descending)));
    }

    [TestMethod]
    public void Orders_SecondOrderBreaksTies()
    {
        _service.Seed(new Account { Name = "Alpha", NumberOfEmployees = 5 });
        var query = Query();
        query.AddOrder(Account.Fields.Name, OrderType.Ascending);
        query.AddOrder(Account.Fields.NumberOfEmployees, OrderType.Ascending);
        query.Criteria.AddCondition(Account.Fields.Name, ConditionOperator.Equal, "Alpha");

        var employees = Run(query).Entities.Select(row => row.ToEntity<Account>()).Select(row => row.Id).ToArray();

        Assert.AreEqual(_alpha.Id, employees[1]);
    }

    [TestMethod]
    public void TopCount_LimitsAfterOrdering()
    {
        var query = Query();
        query.TopCount = 2;
        query.AddOrder(Account.Fields.NumberOfEmployees, OrderType.Descending);

        CollectionAssert.AreEqual(new[] { "Gamma", "beta" }, Names(Run(query)));
    }

    [TestMethod]
    public void InnerLink_ReturnsAliasedColumnsAndFiltersOnLink()
    {
        var query = Query();
        var link = query.AddLink(Contact.EntityLogicalName, Account.Fields.PrimaryContactId, Contact.Fields.ContactId);
        link.EntityAlias = "pc";
        link.Columns = new ColumnSet(Contact.Fields.FirstName, Contact.Fields.LastName);
        link.LinkCriteria.AddCondition(Contact.Fields.FirstName, ConditionOperator.Equal, "Anna");

        var row = Run(query).Entities.Single();

        Assert.AreEqual(_alpha.Id, row.Id);
        var first = row.GetAttributeValue<AliasedValue>("pc." + Contact.Fields.FirstName);
        Assert.AreEqual("Anna", first.Value);
        Assert.AreEqual(Contact.EntityLogicalName, first.EntityLogicalName);
        Assert.AreEqual(Contact.Fields.FirstName, first.AttributeLogicalName);
        Assert.AreEqual("Berg", row.GetAttributeValue<AliasedValue>("pc." + Contact.Fields.LastName).Value);
    }

    [TestMethod]
    public void InnerLink_WithFailingLinkCriteria_DropsRow()
    {
        var query = Query();
        var link = query.AddLink(Contact.EntityLogicalName, Account.Fields.PrimaryContactId, Contact.Fields.ContactId);
        link.LinkCriteria.AddCondition(Contact.Fields.FirstName, ConditionOperator.Equal, "Other");

        Assert.IsEmpty(Run(query).Entities);
    }

    [TestMethod]
    public void OuterLink_KeepsRowsWithoutMatch_AndDefaultAliasIsTableAndPosition()
    {
        var query = Query();
        var link = query.AddLink(Contact.EntityLogicalName, Account.Fields.PrimaryContactId, Contact.Fields.ContactId, JoinOperator.LeftOuter);
        link.Columns = new ColumnSet(true);

        var result = Run(query);

        Assert.HasCount(4, result.Entities);
        Assert.AreEqual("Anna", result.Entities[0].GetAttributeValue<AliasedValue>("contact1." + Contact.Fields.FirstName).Value);
        Assert.IsFalse(result.Entities[1].Attributes.Keys.Any(key => key.StartsWith("contact1.", StringComparison.Ordinal)));
        Assert.AreEqual("RetrieveMultiple of 'contact' requests all columns; request only the columns you need.", _service.Diagnostics.Warnings.Single());
    }

    [TestMethod]
    public void ConditionOnLinkAlias_InMainFilter()
    {
        var query = Query();
        var link = query.AddLink(Contact.EntityLogicalName, Account.Fields.PrimaryContactId, Contact.Fields.ContactId, JoinOperator.LeftOuter);
        link.EntityAlias = "pc";
        query.Criteria.AddCondition("pc", Contact.Fields.LastName, ConditionOperator.Null);
        var onRoot = Query();
        onRoot.Criteria.AddCondition(Account.EntityLogicalName, Account.Fields.Name, ConditionOperator.Equal, "Gamma");

        CollectionAssert.AreEqual(new[] { _beta.Id, _gamma.Id, _empty.Id }, Ids(Run(query)));
        CollectionAssert.AreEqual(new[] { _gamma.Id }, Ids(Run(onRoot)));
    }

    [TestMethod]
    public void ConditionOnUnknownAlias_ReportsInvalidArgument()
    {
        var query = Query();
        query.Criteria.AddCondition("nope", Account.Fields.Name, ConditionOperator.Null);

        var fault = Fault(() => Run(query));

        Assert.AreEqual(DataverseErrorCodes.InvalidArgument, fault.ErrorCode);
        Assert.AreEqual("The condition refers to the unknown link entity alias 'nope'.", fault.Message);
    }

    [TestMethod]
    public void InnerLinkToMany_ReturnsOneRowPerMatch()
    {
        var projects = new[] { new Acme_Project { Acme_Name = "P1", Acme_AccountId = _alpha.ToEntityReference() }, new Acme_Project { Acme_Name = "P2", Acme_AccountId = _alpha.ToEntityReference() } };
        _service.Seed(projects);
        var query = Query();
        var link = query.AddLink(Acme_Project.EntityLogicalName, Account.Fields.AccountId, Acme_Project.Fields.Acme_AccountId);
        link.EntityAlias = "p";
        link.Columns = new ColumnSet(Acme_Project.Fields.Acme_Name);

        var result = Run(query);

        CollectionAssert.AreEqual(new object[] { "P1", "P2" }, result.Entities.Select(row => row.GetAttributeValue<AliasedValue>("p.acme_name").Value).ToArray());
    }

    [TestMethod]
    public void RegisteredTables_UnknownQueryColumns_AreReported()
    {
        _service.Metadata.AddTable<Account>().AddTable<Contact>();
        var column = new QueryExpression(Account.EntityLogicalName) { ColumnSet = new ColumnSet("x1") };
        var condition = Where("x2", ConditionOperator.Null);
        var nested = Query();
        nested.Criteria.AddFilter(LogicalOperator.Or).AddCondition("x3", ConditionOperator.Null);
        var order = Query();
        order.AddOrder("x4", OrderType.Ascending);
        var linkFrom = Query();
        linkFrom.AddLink(Contact.EntityLogicalName, "x5", Contact.Fields.ContactId);
        var linkTo = Query();
        linkTo.AddLink(Contact.EntityLogicalName, Account.Fields.PrimaryContactId, "x6");
        var linkColumn = Query();
        linkColumn.AddLink(Contact.EntityLogicalName, Account.Fields.PrimaryContactId, Contact.Fields.ContactId).Columns = new ColumnSet("x7");
        var linkCondition = Query();
        linkCondition.AddLink(Contact.EntityLogicalName, Account.Fields.PrimaryContactId, Contact.Fields.ContactId).LinkCriteria.AddCondition("x8", ConditionOperator.Null);

        var queries = new[] { column, condition, nested, order, linkFrom, linkTo, linkColumn, linkCondition };
        var messages = queries.Select(query => Fault(() => Run(query))).Select(fault => fault.Message).ToArray();

        for (var index = 0; index < messages.Length; index++)
        {
            StringAssert.Contains(messages[index], $"Name = 'x{index + 1}'");
        }

        var aliased = Query();
        aliased.AddLink(Contact.EntityLogicalName, Account.Fields.PrimaryContactId, Contact.Fields.ContactId).EntityAlias = "pc";
        aliased.Criteria.AddCondition("pc", Contact.Fields.FirstName, ConditionOperator.Equal, "Anna");
        Assert.HasCount(1, Run(aliased).Entities);
    }

    [TestMethod]
    [DataRow("Distinct")]
    [DataRow("Join operator Natural")]
    [DataRow("A nested link entity")]
    [DataRow("An order on a link entity")]
    [DataRow("Condition operator BeginsWith")]
    [DataRow("Condition operator Contains")]
    [DataRow("Condition operator Above")]
    public void UnsupportedFeatures_ThrowNotSupportedListingSupport(string feature)
    {
        var query = Query();
        var link = query.AddLink(Contact.EntityLogicalName, Account.Fields.PrimaryContactId, Contact.Fields.ContactId);
        switch (feature)
        {
            case "Distinct": query.Distinct = true; break;
            case "Join operator Natural": link.JoinOperator = JoinOperator.Natural; break;
            case "A nested link entity": link.AddLink(Account.EntityLogicalName, Contact.Fields.ContactId, Account.Fields.PrimaryContactId); break;
            case "An order on a link entity": link.Orders.Add(new OrderExpression(Contact.Fields.FirstName, OrderType.Ascending)); break;
            case "Condition operator BeginsWith": query.Criteria.AddCondition(Account.Fields.Name, ConditionOperator.BeginsWith, "A"); break;
            case "Condition operator Contains": link.LinkCriteria.AddCondition(Contact.Fields.FirstName, ConditionOperator.Contains, "A"); break;
            default: query.Criteria.AddFilter(LogicalOperator.And).AddCondition(Account.Fields.AccountId, ConditionOperator.Above, Guid.Empty); break;
        }

        var exception = Assert.ThrowsExactly<NotSupportedException>(() => Run(query));

        Assert.AreEqual(
            feature + " is not supported by the in-memory query engine. Supported: conditions Between, Equal, GreaterEqual, GreaterThan, In, LessEqual, LessThan, Like, NotEqual, NotNull, Null; AND/OR filters; one level of inner or outer link entities with aliases, columns and link criteria; orders on the main table; TopCount; PageInfo paging with paging cookies; ColumnSet.",
            exception.Message);
    }

    [TestMethod]
    public void ReturnedRows_AreCopies()
    {
        var result = Run(Query());
        result.Entities[0][Account.Fields.Name] = "changed";

        Assert.AreEqual("Alpha", _service.Rows<Account>()[0].Name);
    }

    private static QueryExpression Query()
    {
        return new QueryExpression(Account.EntityLogicalName) { ColumnSet = new ColumnSet(Account.Fields.Name) };
    }

    private static QueryExpression Where(string attribute, ConditionOperator op, params object[] values)
    {
        var query = Query();
        query.Criteria.AddCondition(attribute, op, values);
        return query;
    }

    private EntityCollection Run(QueryExpression query)
    {
        return _service.RetrieveMultiple(query);
    }

    private static string[] Names(EntityCollection result)
    {
        return result.Entities.Select(row => row.ToEntity<Account>().Name).ToArray();
    }

    private static Guid[] Ids(EntityCollection result)
    {
        return result.Entities.Select(row => row.Id).ToArray();
    }
}
