// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using D365Tools.Browser.Capture;
using D365Tools.Browser.Images;
using D365Tools.Browser.Tests.TestSupport;
using D365Tools.Runtime.Errors;
using Microsoft.Playwright;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NSubstitute;

namespace D365Tools.Browser.Tests.Capture;

[TestClass]
public sealed class LanguageAndFitTests
{
    private const string Api = "http://crm.example.invalid/orgdev/api/data/v9.1/";
    private const string User = "11111111-2222-3333-4444-555555555555";
    private static readonly Uri Environment = new("http://crm.example.invalid/orgdev/");

    [TestMethod]
    public async Task Switch_OtherLanguage_PatchesAndRestores()
    {
        using var client = FakeHandler.Client(Answer(current: 1033), out var handler);

        var language = await UserLanguage.SwitchAsync(client, Environment, 1031, CancellationToken.None);
        Assert.IsNotNull(language);
        await language.DisposeAsync();

        var requests = handler.Requests.Select(item => item.Request.Method + " " + item.Request.RequestUri!.AbsoluteUri + " " + item.Body).ToList();
        CollectionAssert.AreEqual(
            new[]
            {
                "GET " + Api + "RetrieveProvisionedLanguages() ",
                "GET " + Api + "WhoAmI ",
                "GET " + Api + "usersettingscollection(" + User + ")?$select=uilanguageid ",
                "PATCH " + Api + "usersettingscollection(" + User + ") {\"uilanguageid\":1031}",
                "PATCH " + Api + "usersettingscollection(" + User + ") {\"uilanguageid\":1033}",
            },
            requests);
        Assert.IsTrue(handler.Requests.Take(3).All(item => item.Request.Headers.Accept.Single().MediaType == "application/json"));
        Assert.AreEqual("application/json", handler.Requests[3].Request.Content!.Headers.ContentType!.MediaType);
        Assert.AreEqual("utf-8", handler.Requests[3].Request.Content!.Headers.ContentType!.CharSet);
    }

    [TestMethod]
    public async Task Switch_SameLanguage_ChangesNothing()
    {
        using var client = FakeHandler.Client(Answer(current: 1031), out var handler);

        Assert.IsNull(await UserLanguage.SwitchAsync(client, Environment, 1031, CancellationToken.None));
        Assert.AreEqual(3, handler.Requests.Count);
    }

    [TestMethod]
    public async Task Switch_LanguageNotProvisioned_Fails()
    {
        using var client = FakeHandler.Client(Answer(current: 1033), out var handler);

        var error = await Assert.ThrowsExactlyAsync<D365Exception>(() => UserLanguage.SwitchAsync(client, Environment, 1036, CancellationToken.None));

        Assert.AreEqual(BrowserErrorKeys.LanguageNotProvisioned, error.Error.Key);
        Assert.AreEqual(1036, error.Arg("language"));
        Assert.AreEqual(1, handler.Requests.Count);
    }

    [TestMethod]
    public async Task Switch_FailingRequest_ReportsTheStatus()
    {
        using var client = FakeHandler.Client(_ => FakeHandler.Json("{}", HttpStatusCode.Forbidden), out _);

        var error = await Assert.ThrowsExactlyAsync<D365Exception>(() => UserLanguage.SwitchAsync(client, Environment, 1031, CancellationToken.None));

        Assert.AreEqual(BrowserErrorKeys.LanguageFailed, error.Error.Key);
        Assert.AreEqual(403, error.Arg("status"));
    }

    [TestMethod]
    public async Task Switch_FailingPatch_ReportsTheStatus()
    {
        var answer = Answer(current: 1033);
        using var client = FakeHandler.Client(request => request.Method == HttpMethod.Patch ? FakeHandler.Json("{}", HttpStatusCode.BadRequest) : answer(request), out _);

        var error = await Assert.ThrowsExactlyAsync<D365Exception>(() => UserLanguage.SwitchAsync(client, Environment, 1031, CancellationToken.None));

        Assert.AreEqual(400, error.Arg("status"));
    }

    [TestMethod]
    public async Task Fit_SmallImage_IsReturnedAsIs()
    {
        var context = Substitute.For<IBrowserContext>();
        var png = Png.Of(800, 600, 10);

        var (image, width, height) = await ImageFit.FitAsync(context, png, png.Length);

        Assert.AreSame(png, image);
        Assert.AreEqual((800, 600), (width, height));
        await context.DidNotReceive().NewPageAsync();
    }

    [TestMethod]
    public async Task Fit_LargeImage_IsScaledOnABlankPageUntilItFits()
    {
        var png = Png.Of(1600, 1000, 376);
        var (context, page, arguments) = Scaler(Png.Of(720, 450, 200), Png.Of(500, 300, 76));

        var (image, width, height) = await ImageFit.FitAsync(context, png, 100);

        Assert.AreEqual((500, 300), (width, height));
        Assert.AreEqual(100, image.Length);
        Assert.AreEqual(2, arguments.Count);
        Assert.AreEqual(Convert.ToBase64String(png), arguments[0]["data"]);
        Assert.AreEqual(Math.Sqrt(100d / 400) * 0.9, (double)arguments[0]["factor"], 1e-9);
        Assert.AreEqual(Math.Sqrt(100d / 400) * 0.9 * Math.Sqrt(100d / 224) * 0.9, (double)arguments[1]["factor"], 1e-9);
        Assert.AreEqual(Convert.ToBase64String(png), arguments[1]["data"]);
        await page.Received(1).CloseAsync();
    }

    [TestMethod]
    public async Task Fit_ImageThatStaysLarge_GivesUpAfterSixRounds()
    {
        var (context, page, arguments) = Scaler(Png.Of(1000, 1000, 2000));

        var error = await Assert.ThrowsExactlyAsync<D365Exception>(() => ImageFit.FitAsync(context, Png.Of(10_000_000, 10_000_000, 2000), 1999));

        Assert.AreEqual(BrowserErrorKeys.ImageTooLarge, error.Error.Key);
        Assert.AreEqual(1999, error.Arg("bytes"));
        Assert.AreEqual(ImageFit.MaxRounds, arguments.Count);
        Assert.AreEqual(6, ImageFit.MaxRounds);
        await page.Received(1).CloseAsync();
    }

    [TestMethod]
    public async Task Fit_TinyResult_IsRefusedBeforeScaling()
    {
        var (context, _, arguments) = Scaler(Png.Of(10, 10));

        await Assert.ThrowsExactlyAsync<D365Exception>(() => ImageFit.FitAsync(context, Png.Of(70, 70, 1000), 100));

        Assert.AreEqual(0, arguments.Count);
    }

    [TestMethod]
    public void Fit_Script_ScalesOnACanvas()
    {
        StringAssert.StartsWith(ImageFit.Script, "async ({ data, factor }) => {");
        StringAssert.Contains(ImageFit.Script, "image.src = 'data:image/png;base64,' + data;");
        StringAssert.Contains(ImageFit.Script, "await image.decode();");
        StringAssert.Contains(ImageFit.Script, "canvas.width = Math.max(1, Math.round(image.width * factor));");
        StringAssert.Contains(ImageFit.Script, "canvas.height = Math.max(1, Math.round(image.height * factor));");
        StringAssert.Contains(ImageFit.Script, "context.imageSmoothingQuality = 'high';");
        StringAssert.Contains(ImageFit.Script, "context.drawImage(image, 0, 0, canvas.width, canvas.height);");
        StringAssert.Contains(ImageFit.Script, "return canvas.toDataURL('image/png').substring('data:image/png;base64,'.length);");
    }

    [TestMethod]
    public void Tracker_IsQuietAfterTheLastRequestEnded()
    {
        var time = new ManualTime();
        var page = Substitute.For<IPage>();
        var tracker = NetworkTracker.Attach(page, time);
        var request = Substitute.For<IRequest>();

        Assert.IsTrue(tracker.IsQuiet(TimeSpan.Zero));
        page.Request += Raise.Event<EventHandler<IRequest>>(page, request);
        page.Request += Raise.Event<EventHandler<IRequest>>(page, request);
        time.Advance(TimeSpan.FromSeconds(5));
        Assert.AreEqual(2, tracker.Running);
        Assert.IsFalse(tracker.IsQuiet(TimeSpan.Zero));
        page.RequestFinished += Raise.Event<EventHandler<IRequest>>(page, request);
        page.RequestFailed += Raise.Event<EventHandler<IRequest>>(page, request);
        Assert.AreEqual(0, tracker.Running);
        Assert.IsFalse(tracker.IsQuiet(TimeSpan.FromSeconds(1)));
        time.Advance(TimeSpan.FromSeconds(1));
        Assert.IsTrue(tracker.IsQuiet(TimeSpan.FromSeconds(1)));
        Assert.IsFalse(tracker.IsQuiet(TimeSpan.FromSeconds(1.5)));
    }

    [TestMethod]
    public void Tracker_RequestStart_RestartsTheQuietTime()
    {
        var time = new ManualTime();
        var tracker = new NetworkTracker(time);
        time.Advance(TimeSpan.FromSeconds(10));

        Assert.IsTrue(tracker.IsQuiet(TimeSpan.FromSeconds(10)));
        tracker.Started();
        tracker.Ended();
        Assert.IsFalse(tracker.IsQuiet(TimeSpan.FromTicks(1)));
    }

    private static Func<HttpRequestMessage, HttpResponseMessage> Answer(int current) => request =>
        request.RequestUri!.AbsoluteUri switch
        {
            var uri when uri.EndsWith("RetrieveProvisionedLanguages()", StringComparison.Ordinal) => FakeHandler.Json("{\"RetrieveProvisionedLanguages\":[1033,1031]}"),
            var uri when uri.EndsWith("WhoAmI", StringComparison.Ordinal) => FakeHandler.Json("{\"UserId\":\"" + User + "\"}"),
            var uri when uri.Contains("$select=uilanguageid", StringComparison.Ordinal) => FakeHandler.Json("{\"uilanguageid\":" + current + "}"),
            _ => new HttpResponseMessage(HttpStatusCode.NoContent),
        };

    private static (IBrowserContext Context, IPage Page, List<Dictionary<string, object>> Arguments) Scaler(params byte[][] results)
    {
        var page = Substitute.For<IPage>();
        var arguments = new List<Dictionary<string, object>>();
        var index = 0;
        page.EvaluateAsync<string>(ImageFit.Script, Arg.Any<object?>()).Returns(call =>
        {
            arguments.Add((Dictionary<string, object>)call.ArgAt<object>(1));
            return Convert.ToBase64String(results[Math.Min(index++, results.Length - 1)]);
        });
        var context = Substitute.For<IBrowserContext>();
        context.NewPageAsync().Returns(page);
        return (context, page, arguments);
    }
}
