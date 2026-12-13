// SPDX-License-Identifier: AGPL-3.0-only

using System;
using D365Tools.Browser.Capture;
using D365Tools.Browser.Images;
using D365Tools.Browser.Tests.TestSupport;
using D365Tools.Runtime.Errors;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace D365Tools.Browser.Tests.Capture;

[TestClass]
public sealed class MaskingAndImageTests
{
    [TestMethod]
    public void Masking_Constants_PaintMarkedElementsBlack()
    {
        Assert.AreEqual("data-dvt-mask", Masking.Attribute);
        Assert.AreEqual("[data-dvt-mask]", Masking.MarkedSelector);
        Assert.AreEqual("#000000", Masking.Color);
    }

    [TestMethod]
    public void Masking_Script_MarksFieldsHeaderFieldsTitleAndGridCells()
    {
        StringAssert.StartsWith(Masking.Script, "({ columns, title }) => {");
        StringAssert.Contains(Masking.Script, "element.setAttribute('data-dvt-mask', ''); count++;");
        StringAssert.Contains(Masking.Script, "if (title) { document.querySelectorAll('[data-id=\"header_title\"]').forEach(mark); }");
        StringAssert.Contains(Masking.Script, "'[data-id^=\"' + column + '.fieldControl\"], [data-id^=\"header_' + column + '.fieldControl\"]'");
        StringAssert.Contains(Masking.Script, "'.wj-header[data-id=\"' + column + '\"]'");
        StringAssert.Contains(Masking.Script, "header.closest('[data-id^=\"dataSetRoot\"]') || document");
        StringAssert.Contains(Masking.Script, "grid.querySelectorAll('[role=\"gridcell\"]')");
        StringAssert.Contains(Masking.Script, "Math.abs(cellBox.left - box.left) < 2 && Math.abs(cellBox.width - box.width) < 2");
        StringAssert.Contains(Masking.Script, "return count;");
    }

    [TestMethod]
    public void Masking_Argument_ChecksAndDeduplicatesColumns()
    {
        var argument = Masking.Argument(["name", "email", "name"], title: true);

        CollectionAssert.AreEqual(new[] { "name", "email" }, (string[])argument["columns"]);
        Assert.IsTrue((bool)argument["title"]);
        Assert.IsFalse((bool)Masking.Argument([], title: false)["title"]);
        var error = Assert.ThrowsExactly<D365Exception>(() => Masking.Argument(["a'b"], title: false));
        Assert.AreEqual("mask", error.Arg("part"));
    }

    [TestMethod]
    public void Png_Size_ReadsTheHeader()
    {
        Assert.AreEqual((1600, 1000), PngImage.Size(Png.Of(1600, 1000)));
    }

    [TestMethod]
    public void Png_Size_RefusesOtherData()
    {
        var shortData = Png.Of(1, 1)[..23];
        var wrongSignature = Png.Of(1, 1);
        wrongSignature[7] = 0;
        var wrongChunk = Png.Of(1, 1);
        wrongChunk[15] = 0;

        foreach (var data in new[] { shortData, wrongSignature, wrongChunk })
        {
            var error = Assert.ThrowsExactly<D365Exception>(() => PngImage.Size(data));
            Assert.AreEqual(BrowserErrorKeys.ImageInvalid, error.Error.Key);
        }
    }

    [TestMethod]
    public void Png_NextFactor_ScalesWithTheSquareRootAndSpares()
    {
        Assert.AreEqual(0.45, PngImage.NextFactor(1, 400, 100), 1e-9);
        Assert.AreEqual(0.225, PngImage.NextFactor(0.5, 400, 100), 1e-9);
    }

    [TestMethod]
    public void Png_Usable_KeepsTheLongerEdgeAt64()
    {
        Assert.AreEqual(64, PngImage.MinimumEdge);
        Assert.IsTrue(PngImage.Usable(128, 10, 0.5));
        Assert.IsTrue(PngImage.Usable(10, 128, 0.5));
        Assert.IsFalse(PngImage.Usable(127, 10, 0.5));
    }

    [TestMethod]
    public void Request_Defaults_AreTheDocumentedOnes()
    {
        var request = new CaptureRequest { Target = new CaptureTarget { Kind = TargetKind.Dashboard } };

        Assert.AreEqual(CaptureScope.Element, request.Scope);
        Assert.AreEqual(1600, request.Width);
        Assert.AreEqual(1000, request.Height);
        Assert.IsNull(request.Language);
        Assert.AreEqual(TimeSpan.FromSeconds(60), request.Timeout);
        Assert.AreEqual(0, request.Mask.Count);
        Assert.IsFalse(request.MaskTitle);
        Assert.IsTrue(request.HideNotifications);
        Assert.AreEqual(800_000, request.PreviewBytes);
    }
}
