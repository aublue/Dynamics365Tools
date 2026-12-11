// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.IO;
using System.Linq;
using D365Tools.Runtime.Errors;
using D365Tools.Solutions.Customizing;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace D365Tools.Solutions.Tests.Customizing;

[TestClass]
public sealed class RepositoryViewsTests : IDisposable
{
    private const string View =
        """
        <?xml version="1.0" encoding="utf-8"?>
        <savedqueries xmlns:xsi="http://www.w3.org/2001/XMLSchema-instance">
          <savedquery>
            <IsCustomizable>1</IsCustomizable>
            <CanBeDeleted>0</CanBeDeleted>
            <isquickfindquery>1</isquickfindquery>
            <isdefault>true</isdefault>
            <savedqueryid>{29006c16-74f0-461f-9603-f9951f616be8}</savedqueryid>
            <layoutxml>
              <grid name="resultset" jump="acme_name" select="1" icon="1" preview="1">
                <row name="result" id="acme_thingid"><cell name="acme_name" width="300" /></row>
              </grid>
            </layoutxml>
            <querytype>4</querytype>
            <fetchxml>
              <fetch version="1.0" mapping="logical">
                <entity name="acme_thing">
                  <attribute name="acme_thingid" />
                  <attribute name="acme_name" />
                  <filter type="or" isquickfindfields="1"><condition attribute="acme_name" operator="like" value="{0}" /></filter>
                </entity>
              </fetch>
            </fetchxml>
            <LocalizedNames>
              <LocalizedName description="Quick Find Things" languagecode="1033" />
              <LocalizedName description="Schnellsuche" languagecode="1031" />
              <LocalizedName description="ignored" languagecode="x" />
            </LocalizedNames>
            <Descriptions><Description description="Searches things" languagecode="1033" /><Description languagecode="1031" /></Descriptions>
          </savedquery>
        </savedqueries>
        """;

    private readonly string _folder = Path.Combine(Path.GetTempPath(), "d365t-views-" + Guid.NewGuid().ToString("N"));

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private string Write(string relative, string content)
    {
        var path = Path.Combine(_folder, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
        return path;
    }

    [TestMethod]
    public void Read_ParsesTheUnpackedViews_InFileOrder()
    {
        var path = Write("Entities/Acme_Thing/SavedQueries/b.xml", View);
        Write("Entities/Acme_Thing/SavedQueries/a.xml", "<savedquery><fetchxml>&lt;fetch&gt;&lt;entity name=\"acme_thing\" /&gt;&lt;/fetch&gt;</fetchxml><layoutxml>&lt;grid&gt;&lt;row /&gt;&lt;/grid&gt;</layoutxml><querytype>x</querytype></savedquery>");
        Write("Entities/Acme_Thing/SavedQueries/c.txt", "ignored");

        var views = RepositoryViews.Read(_folder, "acme_thing");

        Assert.AreEqual(2, views.Count);
        var plain = views[0];
        Assert.AreEqual((Guid.Empty, ViewQueryTypes.Public, false, false, 0), (plain.Id, plain.QueryType, plain.IsDefault, plain.IsQuickFind, plain.Names.Count));
        Assert.AreEqual("acme_thing", plain.Query.Table);
        var quickFind = views[1];
        Assert.AreEqual(path, quickFind.Path);
        Assert.AreEqual(Guid.Parse("29006c16-74f0-461f-9603-f9951f616be8"), quickFind.Id);
        Assert.AreEqual((ViewQueryTypes.QuickFind, true, true), (quickFind.QueryType, quickFind.IsDefault, quickFind.IsQuickFind));
        CollectionAssert.AreEqual(new[] { 1031, 1033 }, quickFind.Names.Keys.ToArray());
        Assert.AreEqual("Schnellsuche", quickFind.Names[1031]);
        Assert.AreEqual(("Searches things", string.Empty), (quickFind.Descriptions[1033], quickFind.Descriptions[1031]));
        Assert.AreEqual("acme_thingid", quickFind.Query.Layout.RowId);
        ViewChecks.Check(quickFind.Query, "acme_thing", quickFind.QueryType, null);
    }

    [TestMethod]
    public void Find_ByIdOrByAnyName()
    {
        Write("Entities/acme_thing/SavedQueries/b.xml", View);
        var views = RepositoryViews.Read(_folder, "acme_thing");

        Assert.AreSame(views[0], RepositoryViews.Find(views, "29006c16-74f0-461f-9603-f9951f616be8"));
        Assert.AreSame(views[0], RepositoryViews.Find(views, "schnellsuche"));
        var exception = Assert.ThrowsExactly<D365Exception>(() => RepositoryViews.Find(views, "00000000-0000-0000-0000-000000000001"));
        Assert.AreEqual("customizing.repository.viewNotFound", exception.ErrorCode);
    }

    [TestMethod]
    public void Read_MissingFolders_Fail()
    {
        Assert.AreEqual("solution.folder.notFound", Assert.ThrowsExactly<D365Exception>(() => RepositoryViews.Read(_folder, "acme_thing")).ErrorCode);
        Directory.CreateDirectory(_folder);
        Assert.AreEqual("customizing.repository.viewsNotFound", Assert.ThrowsExactly<D365Exception>(() => RepositoryViews.Read(_folder, "acme_thing")).ErrorCode);
        Directory.CreateDirectory(Path.Combine(_folder, "Entities", "acme_thing"));
        Assert.AreEqual("customizing.repository.viewsNotFound", Assert.ThrowsExactly<D365Exception>(() => RepositoryViews.Read(_folder, "acme_thing")).ErrorCode);
    }

    [TestMethod]
    public void Read_MalformedFile_Fails()
    {
        Write("Entities/acme_thing/SavedQueries/a.xml", "<savedqueries>");

        Assert.AreEqual("customizing.view.xmlInvalid", Assert.ThrowsExactly<D365Exception>(() => RepositoryViews.Read(_folder, "acme_thing")).ErrorCode);
    }

    [TestMethod]
    public void Arguments_MustNotBeNull()
    {
        Directory.CreateDirectory(_folder);
        Assert.ThrowsExactly<ArgumentNullException>(() => RepositoryViews.Read(_folder, null!));
        Assert.AreEqual("views", Assert.ThrowsExactly<ArgumentNullException>(() => RepositoryViews.Find(null!, "x")).ParamName);
    }

    [TestMethod]
    public void Read_OtherTablesOnly_Fails()
    {
        Directory.CreateDirectory(Path.Combine(_folder, "Entities", "acme_other"));

        Assert.AreEqual("customizing.repository.viewsNotFound", Assert.ThrowsExactly<D365Exception>(() => RepositoryViews.Read(_folder, "acme_thing")).ErrorCode);
    }

    [TestMethod]
    public void Read_ViewWithoutLayout_ReportsAnEmptyDocument()
    {
        Write("Entities/acme_thing/SavedQueries/a.xml", "<savedqueries><savedquery><fetchxml><fetch><entity name=\"acme_thing\" /></fetch></fetchxml></savedquery></savedqueries>");

        var exception = Assert.ThrowsExactly<D365Exception>(() => RepositoryViews.Read(_folder, "acme_thing"));

        Assert.AreEqual("customizing.view.xmlInvalid", exception.ErrorCode);
        StringAssert.StartsWith(exception.Error.Arguments.Single().Value?.ToString(), "Root element is missing", StringComparison.Ordinal);
    }
}
