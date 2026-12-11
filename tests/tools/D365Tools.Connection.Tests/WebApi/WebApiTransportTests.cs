// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.ServiceModel;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using D365Tools.Connection.Tests.TestSupport;
using D365Tools.Connection.WebApi;
using D365Tools.Runtime.Errors;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Microsoft.Xrm.Sdk;

namespace D365Tools.Connection.Tests.WebApi;

[TestClass]
public sealed class WebApiTransportTests
{
    private const string BatchResponse =
        "--batchresponse_1\r\nContent-Type: multipart/mixed; boundary=changesetresponse_1\r\n\r\n"
        + "--changesetresponse_1\r\nContent-Type: application/http\r\nContent-Transfer-Encoding: binary\r\nContent-ID: 1\r\n\r\n"
        + "HTTP/1.1 204 No Content\r\nOData-EntityId: http://server/org/api/data/v9.1/accounts(11111111-1111-1111-1111-111111111111)\r\n\r\n\r\n"
        + "--changesetresponse_1\r\nContent-Type: application/http\r\nContent-Transfer-Encoding: binary\r\nContent-ID: 2\r\n\r\n"
        + "HTTP/1.1 200 OK\r\nContent-Type: application/json\r\n\r\n{\"value\":1}\r\n"
        + "--changesetresponse_1--\r\n--batchresponse_1--\r\n";

    private const string FailedBatchResponse =
        "--batchresponse_1\r\nContent-Type: application/http\r\n\r\n"
        + "HTTP/1.1 404 Not Found\r\nContent-Type: application/json\r\n\r\n{\"error\":{\"code\":\"0x80040217\",\"message\":\"gone\"}}\r\n"
        + "--batchresponse_1--\r\n";

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public void Faults_DataverseError_BecomesFaultWithCode()
    {
        var exception = (FaultException<OrganizationServiceFault>)WebApiFaults.Create(
            HttpStatusCode.NotFound, """{"error":{"code":"0x80040217","message":"Account does not exist"}}""", "server");

        Assert.AreEqual(unchecked((int)0x80040217), exception.Detail.ErrorCode);
        Assert.AreEqual("Account does not exist", exception.Detail.Message);
        Assert.AreEqual("Account does not exist", exception.Message);
    }

    [TestMethod]
    public void Faults_ErrorWithoutMessage_UsesCode()
    {
        Assert.AreEqual("0X80040237", WebApiFaults.Parse("""{"error":{"code":"0X80040237"}}""")!.Message);
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("<html>not json</html>")]
    [DataRow("""["array"]""")]
    [DataRow("""{"other":1}""")]
    [DataRow("""{"error":{"message":"no code"}}""")]
    [DataRow("""{"error":{"code":"80040217"}}""")]
    [DataRow("""{"error":{"code":"0xZZ"}}""")]
    public void Faults_BodyWithoutDataverseCode_IsRequestFailed(string body)
    {
        var exception = (D365Exception)WebApiFaults.Create(HttpStatusCode.InternalServerError, body, "server");

        Assert.AreEqual(ConnectionErrorKeys.WebApiRequestFailed, exception.Error.Key);
        Assert.AreEqual(500, exception.Error.Arguments.Single().Value);
        Assert.IsNull(WebApiFaults.Parse(body));
    }

    [TestMethod]
    public void Faults_Unauthorized_IsWindowsAuthenticationFailed()
    {
        var exception = (D365Exception)WebApiFaults.Create(HttpStatusCode.Unauthorized, """{"error":{"code":"0x80040220"}}""", "crm.contoso.local");

        Assert.AreEqual(ConnectionErrorKeys.WindowsAuthenticationFailed, exception.Error.Key);
        Assert.AreEqual("crm.contoso.local", exception.Error.Arguments.Single().Value);
    }

    [TestMethod]
    [DataRow("http://server/org/api/data/v9.1/accounts(11111111-1111-1111-1111-111111111111)", "11111111-1111-1111-1111-111111111111")]
    [DataRow("(11111111-1111-1111-1111-111111111111)", "11111111-1111-1111-1111-111111111111")]
    [DataRow("accounts(not-a-guid)", null)]
    [DataRow("no parenthesis", null)]
    [DataRow(null, null)]
    public void ParseEntityId_ReadsTheIdInParentheses(string? header, string? expected)
    {
        Assert.AreEqual(expected is null ? null : Guid.Parse(expected), WebApiResult.ParseEntityId(header));
    }

    [TestMethod]
    public void ODataText_QuotesAndFormatsRows()
    {
        Assert.AreEqual("'it''s'", ODataText.Quote("it's"));
        Assert.AreEqual("accounts(11111111-1111-1111-1111-111111111111)", ODataText.Row("accounts", Guid.Parse("11111111-1111-1111-1111-111111111111")));
    }

    [TestMethod]
    public void Batch_WriteAtomic_PutsOperationsIntoOneChangeSet()
    {
        WebApiOperation[] operations =
        [
            new(HttpMethod.Post, "accounts", new JsonObject { ["name"] = "a" }),
            new(HttpMethod.Delete, "accounts(1)", IfMatch: "*"),
        ];

        var (body, boundary) = WebApiBatch.Write(operations, new Uri(FakeWebApi.Root), atomic: true, "x");

        Assert.AreEqual("batch_x", boundary);
        Assert.AreEqual(
            "--batch_x\r\nContent-Type: multipart/mixed; boundary=changeset_x\r\n\r\n"
            + "--changeset_x\r\nContent-Type: application/http\r\nContent-Transfer-Encoding: binary\r\nContent-ID: 1\r\n\r\n"
            + "POST http://server/org/api/data/v9.1/accounts HTTP/1.1\r\nPrefer: odata.include-annotations=\"*\"\r\nContent-Type: application/json\r\n\r\n{\"name\":\"a\"}\r\n"
            + "--changeset_x\r\nContent-Type: application/http\r\nContent-Transfer-Encoding: binary\r\nContent-ID: 2\r\n\r\n"
            + "DELETE http://server/org/api/data/v9.1/accounts(1) HTTP/1.1\r\nPrefer: odata.include-annotations=\"*\"\r\nIf-Match: *\r\n\r\n"
            + "--changeset_x--\r\n--batch_x--\r\n",
            body);
    }

    [TestMethod]
    public void Batch_WriteNonAtomic_WritesPlainParts()
    {
        var (body, _) = WebApiBatch.Write([new(HttpMethod.Get, "WhoAmI")], new Uri(FakeWebApi.Root), atomic: false, "y");

        Assert.AreEqual(
            "--batch_y\r\nContent-Type: application/http\r\nContent-Transfer-Encoding: binary\r\n\r\n"
            + "GET http://server/org/api/data/v9.1/WhoAmI HTTP/1.1\r\nPrefer: odata.include-annotations=\"*\"\r\n\r\n"
            + "--batch_y--\r\n",
            body);
    }

    [TestMethod]
    public void Batch_Read_ReturnsPartsOfNestedChangeSets()
    {
        var parts = WebApiBatch.Read(BatchResponse);

        Assert.AreEqual(2, parts.Count);
        Assert.AreEqual(HttpStatusCode.NoContent, parts[0].Status);
        Assert.AreEqual("http://server/org/api/data/v9.1/accounts(11111111-1111-1111-1111-111111111111)", parts[0].EntityId);
        Assert.AreEqual(string.Empty, parts[0].Body);
        Assert.IsTrue(parts[0].Succeeded);
        Assert.AreEqual(HttpStatusCode.OK, parts[1].Status);
        Assert.AreEqual("{\"value\":1}", parts[1].Body);
        Assert.IsNull(parts[1].EntityId);
    }

    [TestMethod]
    [DataRow(199, false)]
    [DataRow(200, true)]
    [DataRow(299, true)]
    [DataRow(300, false)]
    public void BatchPart_SucceedsFor2xx(int status, bool succeeded)
    {
        Assert.AreEqual(succeeded, new WebApiBatchPart((HttpStatusCode)status, string.Empty, null).Succeeded);
    }

    [TestMethod]
    public void Batch_ReadWithoutParts_IsEmpty()
    {
        Assert.AreEqual(0, WebApiBatch.Read("--batchresponse_1--\nHTTP/1.0 is not a part").Count);
    }

    [TestMethod]
    public void Batch_ReadEndingInHeaders_HasEmptyBody()
    {
        var part = WebApiBatch.Read("HTTP/1.1 204 No Content\nOData-EntityId: (x)").Single();

        Assert.AreEqual(HttpStatusCode.NoContent, part.Status);
        Assert.AreEqual("(x)", part.EntityId);
        Assert.AreEqual(string.Empty, part.Body);
    }

    [TestMethod]
    public void Batch_ReadEndingWithoutBoundary_KeepsBody()
    {
        var parts = WebApiBatch.Read("HTTP/1.1 200 OK\nodata-entityid: (x)\n\n{\"a\":1}");

        Assert.AreEqual("{\"a\":1}", parts.Single().Body);
        Assert.AreEqual("(x)", parts.Single().EntityId);
    }

    [TestMethod]
    public async Task Send_SetsHeadersBodyAndReadsEntityId()
    {
        using var fake = new FakeWebApi();
        fake.NoContent(HttpMethod.Patch, "accounts(", "http://server/org/api/data/v9.1/accounts(11111111-1111-1111-1111-111111111111)");
        using var transport = fake.Transport();

        var result = await transport.SendAsync(new WebApiOperation(HttpMethod.Patch, "accounts(1)", new JsonObject { ["name"] = "a" }, "*"), TestContext.CancellationToken);

        var request = fake.Requests.Single();
        Assert.AreEqual("PATCH", request.Method);
        Assert.AreEqual(FakeWebApi.Root + "accounts(1)", request.Url);
        Assert.AreEqual("{\"name\":\"a\"}", request.Body);
        Assert.AreEqual("*", request.Headers["If-Match"]);
        Assert.AreEqual("odata.include-annotations=\"*\"", request.Headers["Prefer"]);
        Assert.AreEqual("application/json", request.Headers["Accept"]);
        Assert.AreEqual("4.0", request.Headers["OData-MaxVersion"]);
        Assert.AreEqual("4.0", request.Headers["OData-Version"]);
        StringAssert.StartsWith(request.Headers["Content-Type"], "application/json");
        Assert.AreEqual(Guid.Parse("11111111-1111-1111-1111-111111111111"), result.EntityId);
        Assert.IsNull(result.Body);
    }

    [TestMethod]
    public async Task Send_GetWithoutBody_HasNoIfMatchAndParsesJson()
    {
        using var fake = new FakeWebApi();
        fake.Json(HttpMethod.Get, "WhoAmI", """{"UserId":"x"}""");
        using var transport = fake.Transport();

        var result = await transport.SendAsync(new WebApiOperation(HttpMethod.Get, "WhoAmI"), TestContext.CancellationToken);

        Assert.AreEqual("x", (string?)result.Body!["UserId"]);
        Assert.IsNull(result.EntityId);
        Assert.IsFalse(fake.Requests.Single().Headers.ContainsKey("If-Match"));
        Assert.AreEqual(string.Empty, fake.Requests.Single().Body);
    }

    [TestMethod]
    public async Task Send_Failure_ThrowsFault()
    {
        using var fake = new FakeWebApi();
        fake.Error(HttpMethod.Get, "accounts", "0x80040217", HttpStatusCode.NotFound);
        using var transport = fake.Transport();

        var fault = await Assert.ThrowsExactlyAsync<FaultException<OrganizationServiceFault>>(
            () => transport.SendAsync(new WebApiOperation(HttpMethod.Get, "accounts(1)"), TestContext.CancellationToken));

        Assert.AreEqual(unchecked((int)0x80040217), fault.Detail.ErrorCode);
    }

    [TestMethod]
    public async Task Send_LongGet_GoesThroughBatch()
    {
        using var fake = new FakeWebApi();
        fake.Route(HttpMethod.Post, "$batch", _ => FakeWebApi.Response(
            HttpStatusCode.OK,
            "--b\r\nContent-Type: application/http\r\n\r\nHTTP/1.1 200 OK\r\nContent-Type: application/json\r\n\r\n{\"value\":[]}\r\n--b--\r\n",
            "multipart/mixed; boundary=b"));
        using var transport = fake.Transport();
        var path = "accounts?fetchXml=" + new string('x', WebApiTransport.MaxUrlLength - FakeWebApi.Root.Length);

        var result = await transport.SendAsync(new WebApiOperation(HttpMethod.Get, path), TestContext.CancellationToken);

        var request = fake.Requests.Single();
        Assert.AreEqual("POST", request.Method);
        Assert.AreEqual(FakeWebApi.Root + "$batch", request.Url);
        Assert.AreEqual("multipart/mixed; boundary=batch_b1", request.Headers["Content-Type"]);
        StringAssert.Contains(request.Body, "GET " + FakeWebApi.Root + path + " HTTP/1.1");
        Assert.IsFalse(request.Body.Contains("changeset", StringComparison.Ordinal));
        Assert.AreEqual(0, ((JsonArray)result.Body!["value"]!).Count);
    }

    [TestMethod]
    public async Task Send_GetAtTheLengthLimit_IsSentDirectly()
    {
        using var fake = new FakeWebApi();
        fake.Json(HttpMethod.Get, "accounts", "{}");
        using var transport = fake.Transport();
        var path = "accounts?fetchXml=" + new string('x', WebApiTransport.MaxUrlLength - FakeWebApi.Root.Length - 18);

        await transport.SendAsync(new WebApiOperation(HttpMethod.Get, path), TestContext.CancellationToken);

        Assert.AreEqual("GET", fake.Requests.Single().Method);
    }

    [TestMethod]
    public async Task Send_LongPost_IsSentDirectly()
    {
        using var fake = new FakeWebApi();
        fake.NoContent(HttpMethod.Post, "accounts");
        using var transport = fake.Transport();

        await transport.SendAsync(new WebApiOperation(HttpMethod.Post, "accounts?x=" + new string('x', WebApiTransport.MaxUrlLength)), TestContext.CancellationToken);

        Assert.AreEqual("POST", fake.Requests.Single().Method);
    }

    [TestMethod]
    public async Task SendBatch_ReturnsResultsInOrder()
    {
        using var fake = new FakeWebApi();
        fake.Route(HttpMethod.Post, "$batch", _ => FakeWebApi.Response(HttpStatusCode.OK, BatchResponse, "multipart/mixed; boundary=batchresponse_1"));
        using var transport = fake.Transport();

        var results = await transport.SendBatchAsync([new(HttpMethod.Post, "accounts"), new(HttpMethod.Get, "x")], atomic: true, TestContext.CancellationToken);

        Assert.AreEqual(Guid.Parse("11111111-1111-1111-1111-111111111111"), results[0].EntityId);
        Assert.IsNull(results[0].Body);
        Assert.AreEqual(1, (int)results[1].Body!["value"]!);
        StringAssert.Contains(fake.Requests.Single().Body, "changeset_b1");
    }

    [TestMethod]
    public async Task SendBatch_FailedPart_ThrowsItsFault()
    {
        using var fake = new FakeWebApi();
        fake.Route(HttpMethod.Post, "$batch", _ => FakeWebApi.Response(HttpStatusCode.NotFound, FailedBatchResponse, "multipart/mixed; boundary=batchresponse_1"));
        using var transport = fake.Transport();

        var fault = await Assert.ThrowsExactlyAsync<FaultException<OrganizationServiceFault>>(
            () => transport.SendBatchAsync([new(HttpMethod.Delete, "accounts(1)")], atomic: true, TestContext.CancellationToken));

        Assert.AreEqual("gone", fault.Detail.Message);
    }

    [TestMethod]
    public async Task SendBatch_FailedRequestWithoutParts_ThrowsStatus()
    {
        using var fake = new FakeWebApi();
        fake.Route(HttpMethod.Post, "$batch", _ => FakeWebApi.Response(HttpStatusCode.Unauthorized, "denied", "text/plain"));
        using var transport = fake.Transport();

        var exception = await Assert.ThrowsExactlyAsync<D365Exception>(
            () => transport.SendBatchAsync([new(HttpMethod.Get, "x")], atomic: false, TestContext.CancellationToken));

        Assert.AreEqual(ConnectionErrorKeys.WindowsAuthenticationFailed, exception.Error.Key);
        Assert.AreEqual("server", exception.Error.Arguments.Single().Value);
    }

    [TestMethod]
    public async Task Constructor_DefaultBatchIds_AreUnique()
    {
        using var fake = new FakeWebApi();
        fake.Route(HttpMethod.Post, "$batch", _ => FakeWebApi.Response(HttpStatusCode.OK, "--b--", "multipart/mixed; boundary=b"));
        using var transport = new WebApiTransport(new HttpClient(fake), new Uri(FakeWebApi.Root));

        await transport.SendBatchAsync([], atomic: false, TestContext.CancellationToken);
        await transport.SendBatchAsync([], atomic: false, TestContext.CancellationToken);

        Assert.AreEqual(new Uri(FakeWebApi.Root), transport.ApiRoot);
        var boundaries = fake.Requests.Select(request => request.Headers["Content-Type"]).ToArray();
        StringAssert.Matches(boundaries[0], new System.Text.RegularExpressions.Regex("^multipart/mixed; boundary=batch_[0-9a-f]{32}$"));
        Assert.AreNotEqual(boundaries[0], boundaries[1]);
    }
}
