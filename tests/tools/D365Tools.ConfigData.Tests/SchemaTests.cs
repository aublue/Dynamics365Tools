// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Linq;
using D365Tools.ConfigData.Schema;
using D365Tools.ConfigData.Tests.TestSupport;
using D365Tools.Runtime.Errors;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Microsoft.Xrm.Sdk.Query;

namespace D365Tools.ConfigData.Tests;

[TestClass]
public sealed class SchemaTests
{
    private const string Id = """<field name="acme_aid" type="guid" primaryKey="true" />""";

    private static string A(string fields = "", string extra = "") =>
        $"""<entity name="acme_a" displayname="A" primaryidfield="acme_aid"><fields>{Id}{fields}</fields>{extra}</entity>""";

    private static ResolvedSchema Parse(params string[] entities) => SchemaLoader.Parse("<entities>" + string.Concat(entities) + "</entities>", "schema.xml");

    private static D365Exception Fails(params string[] entities) => Assert.ThrowsExactly<D365Exception>(() => Parse(entities));

    private static string Filter(string fetch) => "<filter>" + System.Security.SecurityElement.Escape(fetch) + "</filter>";

    [TestMethod]
    public void TheGoldenSchema_IsOrderedByDependencies_AndKeepsTheFileOrder()
    {
        var schema = SchemaLoader.Parse(Acme.Golden("data_schema.xml"), "s");

        CollectionAssert.AreEqual(new[] { "acme_region", "acme_category", "acme_setting" }, schema.Tables.Select(table => table.Name).ToArray());
        CollectionAssert.AreEqual(new[] { "acme_setting", "acme_category", "acme_region" }, schema.FileOrder.ToArray());
        var category = schema.Table("acme_category")!;
        CollectionAssert.AreEqual(new[] { "acme_defaultsettingid", "acme_parentcategoryid" }, category.Deferred.Order(StringComparer.Ordinal).ToArray(), "lookups to later tables and to the own table");
        CollectionAssert.AreEqual(new[] { "acme_setting" }, category.SoftDependencies.ToArray(), "self references are no dependencies");
        CollectionAssert.AreEqual(new[] { "acme_categoryid", "acme_name" }, schema.Table("acme_setting")!.Key.Select(column => column.Name).ToArray());
        CollectionAssert.AreEqual(new[] { "acme_category" }, schema.Table("acme_setting")!.HardDependencies.ToArray());
        Assert.AreEqual(0, schema.Table("acme_region")!.Key.Count, "updateCompare on the primary key is the id match");
        Assert.AreEqual("Setting", schema.Table("acme_setting")!.DisplayName);
        Assert.AreEqual("statecode", schema.Table("acme_setting")!.State!.Name);
        Assert.IsNull(schema.Table("acme_region")!.State);
        var relationship = schema.Table("acme_setting")!.ManyToMany.Single();
        Assert.AreEqual(("acme_setting_region", "acme_setting_region", "acme_settingid", "acme_region", "acme_regionid"), (relationship.Name, relationship.IntersectTable, relationship.TableColumn, relationship.OtherTable, relationship.OtherColumn));
        Assert.AreEqual(0, schema.Table("acme_category")!.ManyToMany.Count, "one-to-many relationships are not data");
    }

    [TestMethod]
    public void TypesAndLookupTargets_AreRead()
    {
        var schema = Parse(A("""<field name="acme_owner" type="EntityReference" lookupType="team| systemuser" /><field name="acme_n" type="number" />"""));

        var owner = schema.Table("acme_a")!.Column("acme_owner")!;
        Assert.AreEqual(CmtType.EntityReference, owner.Type);
        CollectionAssert.AreEqual(new[] { "team", "systemuser" }, owner.Targets.ToArray());
        Assert.IsTrue(owner.IsLookup);
        Assert.IsFalse(schema.Table("acme_a")!.Column("acme_n")!.IsLookup);
        Assert.AreEqual(0, schema.Table("acme_a")!.Column("acme_n")!.Targets.Count);
        Assert.IsNull(schema.Table("acme_a")!.Column("acme_missing"));
        Assert.AreEqual("A", schema.Table("acme_a")!.DisplayName);
    }

    [TestMethod]
    public void TheDisplayName_DefaultsToTheName() =>
        Assert.AreEqual("acme_b", Parse("""<entity name="acme_b" primaryidfield="acme_bid"><fields><field name="acme_bid" type="guid" /></fields></entity>""").Tables[0].DisplayName);

    [TestMethod]
    public void TablesWithoutFieldsOrRelationships_AreRefusedForTheMissingId()
    {
        var error = Fails("""<entity name="acme_b" primaryidfield="acme_bid" />""");

        Assert.AreEqual("configdata.schema.primaryKeyMissing", error.ErrorCode);
        Assert.AreEqual("acme_b", error.Arg("table"));
        Assert.AreEqual("acme_bid", error.Arg("column"));
    }

    [TestMethod]
    public void APrimaryIdOfAnotherType_IsRefused() =>
        Assert.AreEqual("configdata.schema.primaryKeyMissing", Fails("""<entity name="acme_b" primaryidfield="acme_bid"><fields><field name="acme_bid" type="string" /></fields></entity>""").ErrorCode);

    [TestMethod]
    [DataRow("<root />", "<root>")]
    [DataRow("<entities", null)]
    public void FilesThatAreNoSchema_AreRefused(string text, string? detail)
    {
        var error = Assert.ThrowsExactly<D365Exception>(() => SchemaLoader.Parse(text, "schema.xml"));

        Assert.AreEqual("configdata.schema.invalid", error.ErrorCode);
        Assert.AreEqual("schema.xml", error.Arg("path"));
        Assert.AreEqual(detail ?? error.Arg("detail"), error.Arg("detail"));
        Assert.IsFalse(string.IsNullOrEmpty((string?)error.Arg("detail")));
    }

    [TestMethod]
    public void DocumentTypeDefinitions_AreRefused() =>
        Assert.AreEqual("configdata.schema.invalid", Assert.ThrowsExactly<D365Exception>(() => SchemaLoader.Parse("<!DOCTYPE entities [<!ENTITY x \"y\">]><entities />", "s")).ErrorCode);

    [TestMethod]
    [DataRow("""<entity primaryidfield="x" />""", "entities", "entity", "name")]
    [DataRow("""<entity name="acme_b" />""", "acme_b", "entity", "primaryidfield")]
    [DataRow("""<entity name="acme_b" primaryidfield="acme_bid"><fields><field type="guid" /></fields></entity>""", "acme_b", "field", "name")]
    [DataRow("""<entity name="acme_b" primaryidfield="acme_bid"><fields><field name="acme_bid" /></fields></entity>""", "acme_b", "field", "type")]
    [DataRow("""<entity name="acme_b" primaryidfield="acme_bid"><fields><field name="acme_bid" type="guid" /></fields><relationships><relationship manyToMany="true" /></relationships></entity>""", "acme_b", "relationship", "name")]
    public void MissingAttributes_AreNamed(string entity, string table, string element, string attribute)
    {
        var error = Fails(entity);

        Assert.AreEqual("configdata.schema.attributeMissing", error.ErrorCode);
        Assert.AreEqual(table, error.Arg("table"));
        Assert.AreEqual(element, error.Arg("element"));
        Assert.AreEqual(attribute, error.Arg("attribute"));
    }

    [TestMethod]
    public void DuplicateTablesAndFields_AreRefused()
    {
        var table = Fails(A(), A());
        var field = Fails(A("""<field name="acme_x" type="string" /><field name="acme_x" type="number" />"""));

        Assert.AreEqual("configdata.schema.tableDuplicate", table.ErrorCode);
        Assert.AreEqual("acme_a", table.Arg("table"));
        Assert.AreEqual("configdata.schema.fieldDuplicate", field.ErrorCode);
        Assert.AreEqual("acme_a", field.Arg("table"));
        Assert.AreEqual("acme_x", field.Arg("column"));
    }

    [TestMethod]
    public void UnknownTypes_AndLookupsWithoutTargets_AreRefused()
    {
        var type = Fails(A("""<field name="acme_x" type="partylist" />"""));
        var lookup = Fails(A("""<field name="acme_x" type="entityreference" lookupType=" | " />"""));

        Assert.AreEqual("configdata.schema.fieldUnsupported", type.ErrorCode);
        Assert.AreEqual("acme_x", type.Arg("column"));
        Assert.AreEqual("partylist", type.Arg("type"));
        Assert.AreEqual("acme_a", type.Arg("table"));
        Assert.AreEqual("configdata.schema.lookupTargetMissing", lookup.ErrorCode);
        Assert.AreEqual("acme_a", lookup.Arg("table"));
        Assert.AreEqual("acme_x", lookup.Arg("column"));
    }

    [TestMethod]
    [DataRow("""m2mTargetEntity="acme_b" m2mTargetEntityPrimaryKey="acme_bid" """)]
    [DataRow("""relatedEntityName="acme_ab" m2mTargetEntityPrimaryKey="acme_bid" """)]
    [DataRow("""relatedEntityName="acme_ab" m2mTargetEntity="acme_b" """)]
    [DataRow("""relatedEntityName="acme_ab" m2mTargetEntity="acme_a" m2mTargetEntityPrimaryKey="acme_aid" """)]
    [DataRow("""relatedEntityName="acme_ab" m2mTargetEntity="acme_b" m2mTargetEntityPrimaryKey="acme_bid" isreflexive="True" """)]
    public void ManyToManyRelationships_NeedTheirTargets_AndAnotherTable(string attributes)
    {
        var error = Fails(A(extra: $"""<relationships><relationship name="acme_ab" manyToMany="true" {attributes}/></relationships>"""));

        Assert.AreEqual("configdata.schema.relationshipInvalid", error.ErrorCode);
        Assert.AreEqual("acme_a", error.Arg("table"));
        Assert.AreEqual("acme_ab", error.Arg("relationship"));
    }

    [TestMethod]
    public void HardCycles_AreRefused_SoftCyclesAreDeferred()
    {
        string Table(string name, string other, bool key) =>
            $"""<entity name="{name}" primaryidfield="{name}id"><fields><field name="{name}id" type="guid" /><field name="{other}id" type="entityreference" lookupType="{other}" updateCompare="{key.ToString().ToLowerInvariant()}" /></fields></entity>""";

        var error = Fails(Table("acme_a", "acme_b", true), Table("acme_b", "acme_a", true));
        var soft = Parse(Table("acme_a", "acme_b", false), Table("acme_b", "acme_a", true));

        Assert.AreEqual("configdata.schema.dependencyCycle", error.ErrorCode);
        Assert.AreEqual("acme_a, acme_b", error.Arg("tables"));
        CollectionAssert.AreEqual(new[] { "acme_a", "acme_b" }, soft.Tables.Select(table => table.Name).ToArray());
        CollectionAssert.AreEqual(new[] { "acme_bid" }, soft.Table("acme_a")!.Deferred.ToArray());
        Assert.AreEqual(0, soft.Table("acme_b")!.Deferred.Count);
    }

    [TestMethod]
    public void LookupsToTablesOutsideTheSchema_AreNoDependencies()
    {
        var schema = Parse(A("""<field name="acme_owner" type="entityreference" lookupType="team" updateCompare="true" />"""));

        Assert.AreEqual(0, schema.Tables[0].HardDependencies.Count);
        Assert.AreEqual(0, schema.Tables[0].Deferred.Count);
    }

    [TestMethod]
    public void Filters_AcceptAWholeFetch_OrAFilter_WithEveryOperator()
    {
        var fields = """<field name="acme_name" type="string" /><field name="acme_n" type="number" /><field name="acme_kind" type="optionsetvalue" /><field name="acme_amount" type="money" />""";
        var fetch = """
            <fetch><entity name="acme_a"><filter type="and">
              <condition attribute="acme_name" operator="eq" value="x" />
              <condition attribute="acme_name" operator="ne" value="y" />
              <condition attribute="acme_name" operator="neq" value="z" />
              <condition attribute="acme_name" operator="null" />
              <condition attribute="acme_name" operator="not-null" />
              <condition attribute="acme_kind" operator="in"><value>1</value><value>2</value></condition>
              <condition attribute="acme_name" operator="like" value="a%" />
              <condition attribute="acme_n" operator="gt" value="1" />
              <condition attribute="acme_n" operator="ge" value="2" />
              <condition attribute="acme_amount" operator="lt" value="3.5" />
              <condition attribute="acme_n" operator="le" value="4" />
              <condition attribute="acme_aid" operator="ne" value="10000000-0000-0000-0000-000000000001" />
            </filter></entity></fetch>
            """;

        var filter = Parse(A(fields, Filter(fetch))).Tables[0].Filter;
        var only = Parse(A(fields, Filter("""<filter><condition attribute="acme_n" operator="eq" value="7" /></filter>"""))).Tables[0].Filter;
        var blank = Parse(A(fields, "<filter> </filter>")).Tables[0].Filter;

        CollectionAssert.AreEqual(
            new[]
            {
                ConditionOperator.Equal, ConditionOperator.NotEqual, ConditionOperator.NotEqual, ConditionOperator.Null, ConditionOperator.NotNull, ConditionOperator.In,
                ConditionOperator.Like, ConditionOperator.GreaterThan, ConditionOperator.GreaterEqual, ConditionOperator.LessThan, ConditionOperator.LessEqual, ConditionOperator.NotEqual,
            },
            filter.Select(condition => condition.Operator).ToArray());
        CollectionAssert.AreEqual(new object[] { 1, 2 }, filter[5].Values.ToArray());
        CollectionAssert.AreEqual(new object[] { 3.5m }, filter[9].Values.ToArray());
        CollectionAssert.AreEqual(new object[] { Guid.Parse("10000000-0000-0000-0000-000000000001") }, filter[11].Values.ToArray());
        Assert.AreEqual(0, filter[3].Values.Count);
        var expression = only.Single().ToExpression();
        Assert.AreEqual(("acme_n", ConditionOperator.Equal), (expression.AttributeName, expression.Operator));
        CollectionAssert.AreEqual(new object[] { 7 }, expression.Values.ToArray());
        Assert.AreEqual(0, blank.Count);
    }

    [TestMethod]
    [DataRow("""<filter type="or"><condition attribute="acme_n" operator="eq" value="1" /></filter>""")]
    [DataRow("""<filter><filter /></filter>""")]
    [DataRow("""<filter><condition attribute="acme_n" operator="eq" value="1" /><filter attribute="acme_n" operator="eq" value="1" /></filter>""")]
    [DataRow("""<fetch><entity name="acme_a" /></fetch>""")]
    [DataRow("""<filter><condition attribute="acme_x" operator="eq" value="1" /></filter>""")]
    [DataRow("""<filter><condition operator="eq" value="1" /></filter>""")]
    [DataRow("""<filter><condition attribute="acme_n" operator="between" value="1" /></filter>""")]
    [DataRow("""<filter><condition attribute="acme_n" value="1" /></filter>""")]
    [DataRow("""<filter><condition attribute="acme_n" operator="eq" value="x" /></filter>""")]
    [DataRow("""<filter><condition attribute="acme_n" operator="eq" /></filter>""")]
    [DataRow("""<filter><condition attribute="acme_n" operator="null" value="1" /></filter>""")]
    [DataRow("""<filter><condition attribute="acme_n" operator="in" /></filter>""")]
    [DataRow("""<filter><condition attribute="acme_n" operator="eq"><value>1</value><value>2</value></condition></filter>""")]
    [DataRow("""<filter><condition attribute="acme_tags" operator="null" /></filter>""")]
    [DataRow("""<filter><condition""")]
    public void UnusableFilters_AreRefused(string fetch)
    {
        var error = Fails(A("""<field name="acme_n" type="number" /><field name="acme_tags" type="optionsetvaluecollection" />""", Filter(fetch)));

        Assert.AreEqual("configdata.schema.filterInvalid", error.ErrorCode);
        Assert.AreEqual("acme_a", error.Arg("table"));
        Assert.IsFalse(string.IsNullOrEmpty((string?)error.Arg("detail")));
    }

    [TestMethod]
    public void FilterErrors_ShowTheOffendingElement()
    {
        var error = Fails(A("""<field name="acme_n" type="number" />""", Filter("""<filter><condition attribute="acme_n" operator="eq" value="x" /></filter>""")));
        var root = Fails(A(extra: Filter("""<fetch top="1" />""")));

        Assert.AreEqual("""<condition attribute="acme_n" operator="eq" value="x" />""", error.Arg("detail"));
        Assert.AreEqual("""<fetch top="1" />""", root.Arg("detail"));
    }
}
