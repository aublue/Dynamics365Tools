// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.IO;
using System.Text.Json.Nodes;
using D365Tools.Browser.Capture;
using D365Tools.Connection.Profiles;
using D365Tools.Mcp.Screenshots;
using D365Tools.Mcp.Tests.TestSupport;
using D365Tools.Runtime.Errors;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NSubstitute;

namespace D365Tools.Mcp.Tests.Screenshots;

[TestClass]
public sealed class ScreenshotStoreTests
{
    [TestMethod]
    public void Save_WritesBothFilesBelowDocsScreenshots()
    {
        using var folder = new TempFolder();
        var store = new ScreenshotStore(Path.Combine(folder.Path, ".", "x", ".."));

        var (image, metadata) = store.Save("shot", [1, 2], new JsonObject { ["a"] = "ä<", ["b"] = 1 });

        Assert.AreEqual("docs/screenshots", ScreenshotStore.Folder);
        Assert.AreEqual(("docs/screenshots/shot.png", "docs/screenshots/shot.json"), (image, metadata));
        CollectionAssert.AreEqual(new byte[] { 1, 2 }, File.ReadAllBytes(Path.Combine(folder.Path, "docs", "screenshots", "shot.png")));
        Assert.AreEqual("{\n  \"a\": \"ä<\",\n  \"b\": 1\n}\n", File.ReadAllText(Path.Combine(folder.Path, "docs", "screenshots", "shot.json")).ReplaceLineEndings("\n"));
    }

    [TestMethod]
    public void Save_Again_ReplacesTheFiles()
    {
        using var folder = new TempFolder();
        var store = new ScreenshotStore(folder.Path);

        store.Save("shot", [1, 2, 3], []);
        store.Save("shot", [4], []);

        CollectionAssert.AreEqual(new byte[] { 4 }, File.ReadAllBytes(Path.Combine(folder.Path, "docs", "screenshots", "shot.png")));
    }

    [TestMethod]
    public void Save_LinkedFolder_IsRefused()
    {
        using var folder = new TempFolder();
        using var outside = new TempFolder();
        Directory.CreateDirectory(Path.Combine(folder.Path, "docs"));
        Directory.CreateSymbolicLink(Path.Combine(folder.Path, "docs", "screenshots"), outside.Path);

        var error = Assert.ThrowsExactly<D365Exception>(() => new ScreenshotStore(folder.Path).Save("shot", [1], []));

        Assert.AreEqual("mcp.screenshot.pathInvalid", error.ErrorCode);
        Assert.IsTrue(error.Error.Arguments.TryGetValue("path", out var path));
        Assert.AreEqual(Path.Combine(folder.Path, "docs", "screenshots"), path);
        Assert.AreEqual(0, Directory.GetFiles(outside.Path).Length);
    }

    [TestMethod]
    public void Save_LinkedTopFolder_IsRefused()
    {
        using var folder = new TempFolder();
        using var outside = new TempFolder();
        Directory.CreateSymbolicLink(Path.Combine(folder.Path, "docs"), outside.Path);

        var error = Assert.ThrowsExactly<D365Exception>(() => new ScreenshotStore(folder.Path).Save("shot", [1], []));

        Assert.IsTrue(error.Error.Arguments.TryGetValue("path", out var path));
        Assert.AreEqual(Path.Combine(folder.Path, "docs"), path);
        Assert.AreEqual(0, Directory.GetFileSystemEntries(outside.Path).Length);
    }

    [TestMethod]
    public void Save_FileInsteadOfFolder_IsRefused()
    {
        using var folder = new TempFolder();
        File.WriteAllText(Path.Combine(folder.Path, "docs"), "x");

        var error = Assert.ThrowsExactly<D365Exception>(() => new ScreenshotStore(folder.Path).Save("shot", [1], []));

        Assert.AreEqual("mcp.screenshot.pathInvalid", error.ErrorCode);
    }

    [TestMethod]
    public void Save_LinkedFile_IsRefused()
    {
        using var folder = new TempFolder();
        using var outside = new TempFolder();
        var target = Path.Combine(outside.Path, "victim.png");
        File.WriteAllText(target, "keep");
        Directory.CreateDirectory(Path.Combine(folder.Path, "docs", "screenshots"));
        File.CreateSymbolicLink(Path.Combine(folder.Path, "docs", "screenshots", "shot.png"), target);

        var error = Assert.ThrowsExactly<D365Exception>(() => new ScreenshotStore(folder.Path).Save("shot", [1], []));

        Assert.IsTrue(error.Error.Arguments.TryGetValue("path", out var path));
        Assert.AreEqual(Path.Combine(folder.Path, "docs", "screenshots", "shot.png"), path);
        Assert.AreEqual("keep", File.ReadAllText(target));
    }

    [TestMethod]
    public void Save_LinkedMetadataFile_IsRefusedBeforeTheImageIsWritten()
    {
        using var folder = new TempFolder();
        using var outside = new TempFolder();
        var target = Path.Combine(outside.Path, "victim.json");
        File.WriteAllText(target, "keep");
        Directory.CreateDirectory(Path.Combine(folder.Path, "docs", "screenshots"));
        File.CreateSymbolicLink(Path.Combine(folder.Path, "docs", "screenshots", "shot.json"), target);

        Assert.ThrowsExactly<D365Exception>(() => new ScreenshotStore(folder.Path).Save("shot", [1], []));

        Assert.IsFalse(File.Exists(Path.Combine(folder.Path, "docs", "screenshots", "shot.png")));
        Assert.AreEqual("keep", File.ReadAllText(target));
    }

    [TestMethod]
    public void Save_NameThatLeavesTheFolder_IsRefused()
    {
        using var folder = new TempFolder();

        var error = Assert.ThrowsExactly<D365Exception>(() => new ScreenshotStore(folder.Path).Save("../escape", [1], []));

        Assert.AreEqual("mcp.screenshot.pathInvalid", error.ErrorCode);
        Assert.IsFalse(File.Exists(Path.Combine(folder.Path, "docs", "escape.png")));
    }

    [TestMethod]
    public void Commit_ReadsTheHeadOfTheRoot()
    {
        using var folder = new TempFolder();
        Git(folder.Path, "HEAD", "ref: refs/heads/main\n");
        Git(folder.Path, "refs/heads/main", "aaaa\n");

        Assert.AreEqual("aaaa", new ScreenshotStore(folder.Path).Commit());
    }

    [TestMethod]
    public void Git_DetachedHead_IsTheCommit()
    {
        using var folder = new TempFolder();
        Git(folder.Path, "HEAD", " bbbb \n");

        Assert.AreEqual("bbbb", GitHead.Read(folder.Path));
    }

    [TestMethod]
    public void Git_PackedReference_IsFound()
    {
        using var folder = new TempFolder();
        Git(folder.Path, "HEAD", "ref: refs/heads/main");
        Git(folder.Path, "packed-refs", "# pack-refs with: peeled\ncccc refs/heads/other\ndddd refs/heads/main\n^eeee\n");

        Assert.AreEqual("dddd", GitHead.Read(folder.Path));
    }

    [TestMethod]
    public void Git_LooseReference_WinsOverThePackedOne()
    {
        using var folder = new TempFolder();
        var main = Path.Combine(folder.Path, "main");
        var worktree = Path.Combine(folder.Path, "tree");
        Directory.CreateDirectory(worktree);
        Git(main, "refs/heads/agent", "1111");
        Git(main, "packed-refs", "2222 refs/heads/agent\n");
        Git(main, "worktrees/tree/HEAD", "ref: refs/heads/agent");
        Git(main, "worktrees/tree/commondir", "../..");
        File.WriteAllText(Path.Combine(worktree, ".git"), "gitdir: " + Path.Combine(main, ".git", "worktrees", "tree"));

        Assert.AreEqual("1111", GitHead.Read(worktree));
    }

    [TestMethod]
    public void Git_FileWithoutGitdirPrefix_IsIgnored()
    {
        using var folder = new TempFolder();
        var other = Path.Combine(folder.Path, "other");
        Git(other, "HEAD", "3333");
        var tree = Path.Combine(folder.Path, "tree");
        Directory.CreateDirectory(tree);
        File.WriteAllText(Path.Combine(tree, ".git"), "notdir: " + Path.Combine(other, ".git"));

        Assert.IsNull(GitHead.Read(tree));
    }

    [TestMethod]
    public void Git_LinkedWorktree_UsesTheCommonDirectory()
    {
        using var folder = new TempFolder();
        var main = Path.Combine(folder.Path, "main");
        var worktree = Path.Combine(folder.Path, "tree");
        Directory.CreateDirectory(worktree);
        Git(main, "refs/heads/agent", "ffff");
        Git(main, "worktrees/tree/HEAD", "ref: refs/heads/agent");
        Git(main, "worktrees/tree/commondir", "../..\n");
        File.WriteAllText(Path.Combine(worktree, ".git"), "gitdir: ../main/.git/worktrees/tree\n");

        Assert.AreEqual("ffff", GitHead.Read(worktree));
    }

    [TestMethod]
    public void Git_WorktreeReference_WinsOverTheCommonOne()
    {
        using var folder = new TempFolder();
        var main = Path.Combine(folder.Path, "main");
        var worktree = Path.Combine(folder.Path, "tree");
        Directory.CreateDirectory(worktree);
        Git(main, "refs/bisect/x", "1111");
        Git(main, "worktrees/tree/refs/bisect/x", "2222");
        Git(main, "worktrees/tree/HEAD", "ref: refs/bisect/x");
        Git(main, "worktrees/tree/commondir", "../..");
        File.WriteAllText(Path.Combine(worktree, ".git"), "gitdir: " + Path.Combine(main, ".git", "worktrees", "tree"));

        Assert.AreEqual("2222", GitHead.Read(worktree));
    }

    [TestMethod]
    public void Git_Unknown_IsNull()
    {
        using var folder = new TempFolder();
        Assert.IsNull(GitHead.Read(folder.Path));

        File.WriteAllText(Path.Combine(folder.Path, ".git"), "not a link");
        Assert.IsNull(GitHead.Read(folder.Path));

        File.Delete(Path.Combine(folder.Path, ".git"));
        Directory.CreateDirectory(Path.Combine(folder.Path, ".git"));
        Assert.IsNull(GitHead.Read(folder.Path));

        Git(folder.Path, "HEAD", "ref: refs/heads/main");
        Assert.IsNull(GitHead.Read(folder.Path));
        Git(folder.Path, "packed-refs", "aaaa refs/heads/mainline\nbroken\n");
        Assert.IsNull(GitHead.Read(folder.Path));
    }

    [TestMethod]
    [DataRow("http://crm.example.invalid/orgdev/", "orgdev")]
    [DataRow("http://crm.example.invalid/orgdev", "orgdev")]
    [DataRow("https://contoso.crm4.dynamics.com/", "contoso")]
    [DataRow("https://contoso.crm4.dynamics.com", "contoso")]
    public void Metadata_Organization_IsThePathOrTheFirstLabel(string url, string expected) =>
        Assert.AreEqual(expected, ScreenshotMetadata.Organization(new Uri(url)));

    [TestMethod]
    public void Metadata_ListsEveryTargetPart()
    {
        var id = Guid.Parse("11111111-2222-3333-4444-555555555555");
        var request = new CaptureRequest
        {
            Target = new CaptureTarget
            {
                Kind = TargetKind.Page,
                Table = "t",
                RecordId = id,
                FormId = id,
                ViewId = id,
                DashboardId = id,
                AppId = id,
                WebResource = "w",
                PageName = "p",
                Tab = "a",
                Section = "s",
                Control = "c",
                CommandBar = true,
            },
            Scope = CaptureScope.Viewport,
            Language = 1031,
            Mask = ["x"],
        };
        var result = new CaptureResult([1], 10, 20, [1], 10, 20, "main.aspx", Stable: false, MaskedElements: 0);
        var profile = CaptureScreenshotToolTests.Profile(EnvironmentType.Test);
        var access = new ScreenshotAccess(Substitute.For<IScreenshotBrowser>(), profile, Fixtures.Settings(), new ManualTime());

        var metadata = ScreenshotMetadata.Create("n", request, result, access, null, null);

        Assert.AreEqual(
            """{"name":"n","target":{"kind":"Page","table":"t","recordId":"11111111-2222-3333-4444-555555555555","formId":"11111111-2222-3333-4444-555555555555","viewId":"11111111-2222-3333-4444-555555555555","dashboardId":"11111111-2222-3333-4444-555555555555","appId":"11111111-2222-3333-4444-555555555555","webResource":"w","pageName":"p","tab":"a","section":"s","control":"c","commandBar":true},"url":"main.aspx","environment":{"profile":"lab","type":"test","host":"crm.example.invalid","organization":"orgdev"},"solutions":null,"commit":null,"capturedAt":"2026-01-01T00:00:00Z","viewport":{"width":1600,"height":1000},"scope":"Viewport","language":1031,"image":{"width":10,"height":20},"masked":["x"],"stable":false}""",
            metadata.ToJsonString());
    }

    private static void Git(string root, string file, string content)
    {
        var path = Path.Combine(root, ".git", file);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
    }
}
