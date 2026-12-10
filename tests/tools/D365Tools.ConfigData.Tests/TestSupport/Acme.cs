// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using D365Tools.Testing.Data;
using D365Tools.Testing.Data.Metadata;
using Microsoft.Xrm.Sdk;

namespace D365Tools.ConfigData.Tests.TestSupport;

/// <summary>
/// The invented test model of <c>Golden/data_schema.xml</c>: categories (self reference, cycle with settings), settings
/// with every field type, an updateCompare key of name and category and a many-to-many relationship with regions,
/// and teams outside the data.
/// </summary>
internal static class Acme
{
    public static readonly DateTime Now = new(2026, 12, 10, 8, 0, 0, DateTimeKind.Utc);

    public static readonly Guid Team = Guid.Parse("40000000-0000-0000-0000-000000000001");

    public static readonly Guid Root = Guid.Parse("10000000-0000-0000-0000-000000000001");

    public static readonly Guid Child = Guid.Parse("10000000-0000-0000-0000-000000000002");

    public static readonly Guid First = Guid.Parse("20000000-0000-0000-0000-000000000001");

    public static readonly Guid Second = Guid.Parse("20000000-0000-0000-0000-000000000002");

    public static readonly Guid North = Guid.Parse("30000000-0000-0000-0000-000000000001");

    public static readonly Guid South = Guid.Parse("30000000-0000-0000-0000-000000000002");

    private static readonly (string Table, string Id, (string Name, Type Type)[] Columns)[] Tables =
    [
        ("acme_category", "acme_categoryid",
        [
            ("acme_name", typeof(string)), ("acme_parentcategoryid", typeof(EntityReference)), ("acme_defaultsettingid", typeof(EntityReference)),
            ("acme_sortorder", typeof(int)), ("statecode", typeof(OptionSetValue)), ("statuscode", typeof(OptionSetValue)),
        ]),
        ("acme_setting", "acme_settingid",
        [
            ("acme_name", typeof(string)), ("acme_categoryid", typeof(EntityReference)), ("acme_value", typeof(string)), ("acme_enabled", typeof(bool)),
            ("acme_amount", typeof(Money)), ("acme_ratio", typeof(decimal)), ("acme_factor", typeof(double)), ("acme_big", typeof(long)),
            ("acme_changedon", typeof(DateTime)), ("acme_kind", typeof(OptionSetValue)), ("acme_tags", typeof(OptionSetValueCollection)),
            ("acme_externalid", typeof(Guid)), ("acme_teamid", typeof(EntityReference)), ("statecode", typeof(OptionSetValue)), ("statuscode", typeof(OptionSetValue)),
        ]),
        ("acme_region", "acme_regionid", [("acme_name", typeof(string)), ("acme_code", typeof(string))]),
        ("team", "teamid", [("name", typeof(string))]),
    ];

    /// <summary>Gets the folder of the golden files in the test output.</summary>
    public static string GoldenFolder => Path.Combine(AppContext.BaseDirectory, "Golden");

    /// <summary>Gets a golden file.</summary>
    public static string Golden(string name) => File.ReadAllText(Path.Combine(GoldenFolder, name));

    /// <summary>A service with the model registered and the team "Ops".</summary>
    public static InMemoryOrganizationService Service()
    {
        var service = new InMemoryOrganizationService(new InMemoryServiceOptions { UtcNow = () => Now });
        foreach (var (table, id, columns) in Tables)
        {
            var definition = new TableDefinition(table, id);
            columns.ToList().ForEach(column => definition.WithAttribute(column.Name, column.Type));
            service.Metadata.AddTable(definition);
        }

        service.Metadata.AddRelationship(RelationshipDefinition.ManyToMany("acme_setting_region", "acme_setting_region", "acme_setting", "acme_settingid", "acme_region", "acme_regionid"));
        service.Seed(new Entity("team", Team) { ["name"] = "Ops" });
        service.Diagnostics.Reset();
        return service;
    }

    /// <summary>Seeds the records of <c>Golden/data.xml</c>.</summary>
    public static InMemoryOrganizationService Seeded()
    {
        var service = Service();
        service.Seed(
            new Entity("acme_category", Root) { ["acme_name"] = "Root", ["acme_sortorder"] = 1, ["statecode"] = new OptionSetValue(0), ["statuscode"] = new OptionSetValue(1) },
            new Entity("acme_category", Child)
            {
                ["acme_name"] = "Child", ["acme_parentcategoryid"] = new EntityReference("acme_category", Root) { Name = "Root" },
                ["statecode"] = new OptionSetValue(1), ["statuscode"] = new OptionSetValue(2),
            },
            new Entity("acme_setting", First)
            {
                ["acme_name"] = "Feature.A",
                ["acme_categoryid"] = new EntityReference("acme_category", Root) { Name = "Root" },
                ["acme_value"] = "on\nfor everyone",
                ["acme_enabled"] = true,
                ["acme_amount"] = new Money(12.50m),
                ["acme_ratio"] = 0.250m,
                ["acme_factor"] = 1.5d,
                ["acme_big"] = 9_000_000_000L,
                ["acme_changedon"] = new DateTime(2026, 2, 1, 13, 14, 15, DateTimeKind.Utc),
                ["acme_kind"] = new OptionSetValue(2),
                ["acme_tags"] = new OptionSetValueCollection([new OptionSetValue(3), new OptionSetValue(1)]),
                ["acme_externalid"] = Guid.Parse("0f8fad5b-d9cb-469f-a165-70867728950e"),
                ["acme_teamid"] = new EntityReference("team", Team) { Name = "Ops" },
                ["statecode"] = new OptionSetValue(0),
                ["statuscode"] = new OptionSetValue(1),
            },
            new Entity("acme_setting", Second)
            {
                ["acme_name"] = "Feature.A", ["acme_categoryid"] = new EntityReference("acme_category", Child) { Name = "Child" },
                ["acme_enabled"] = false, ["statecode"] = new OptionSetValue(0), ["statuscode"] = new OptionSetValue(1),
            },
            new Entity("acme_region", North) { ["acme_name"] = "North", ["acme_code"] = "N" },
            new Entity("acme_region", South) { ["acme_name"] = "South" });
        service.Update(new Entity("acme_category", Root) { ["acme_defaultsettingid"] = new EntityReference("acme_setting", First) { Name = "Feature.A" } });
        service.Associate("acme_setting", First, new Relationship("acme_setting_region"), [new EntityReference("acme_region", North), new EntityReference("acme_region", South)]);
        service.Associate("acme_setting", Second, new Relationship("acme_setting_region"), [new EntityReference("acme_region", North)]);
        service.Diagnostics.Reset();
        return service;
    }

    /// <summary>Gets a record by id.</summary>
    public static Entity Row(InMemoryOrganizationService service, string table, Guid id) => service.Rows(table).Single(row => row.Id == id);

    /// <summary>Gets the associated region ids of a setting.</summary>
    public static List<Guid> Regions(InMemoryOrganizationService service, Guid setting) =>
        service.Rows("acme_setting_region").Where(row => row.GetAttributeValue<Guid>("acme_settingid") == setting).Select(row => row.GetAttributeValue<Guid>("acme_regionid")).Order().ToList();
}

/// <summary>A temporary folder with configuration data files.</summary>
internal sealed class Workspace : IDisposable
{
    public Workspace(string? schema = null, string? data = null)
    {
        Root = Path.Combine(Path.GetTempPath(), "d4-configdata-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Folder);
        Write("data_schema.xml", schema ?? Acme.Golden("data_schema.xml"));
        if (data is not null)
        {
            Write("data.xml", data);
        }
    }

    public string Root { get; }

    public string Folder => Path.Combine(Root, "configdata");

    public DataSource Source => new(Folder);

    public static Workspace Golden() => new(data: Acme.Golden("data.xml"));

    public string PathOf(string name) => Path.Combine(Folder, name);

    public string Read(string name) => File.ReadAllText(PathOf(name));

    public Workspace Write(string name, string content)
    {
        File.WriteAllText(PathOf(name), content);
        return this;
    }

    public void Dispose() => Directory.Delete(Root, recursive: true);
}
