// SPDX-License-Identifier: MIT

using System;
using System.Text.RegularExpressions;
using Acme.Model;
using D365Tools.Runtime.Errors;
using Jint.Runtime;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Microsoft.Xrm.Sdk;

namespace D365Tools.Runtime.Validation.Tests;

[TestClass]
public sealed class RecordValidatorTests
{
    private static readonly ValidationLimits Tight =
        new ValidationLimits(TimeSpan.FromSeconds(2), 10_000, 16, 32L * 1024 * 1024, TimeSpan.FromMilliseconds(100));

    [TestMethod]
    public void Validate_Row_UsesItsTableAndColumns()
    {
        var validator = new RecordValidator(Bundles.Load(Bundles.Account));

        var failures = validator.Validate(new Account { AccountNumber = "x", Revenue = new Money(-1m) });

        Assert.HasCount(3, failures);
        Assert.AreEqual(ValidationTextKeys.Validation.Required, failures[0].Key);
        Assert.AreEqual(Account.Fields.Name, failures[0].Field);
        Assert.AreEqual(ValidationTextKeys.Validation.Pattern, failures[1].Key);
        Assert.AreEqual(Account.Fields.AccountNumber, failures[1].Field);
        Assert.AreEqual(ValidationTextKeys.Validation.Min, failures[2].Key);
        Assert.IsTrue(failures[2].Arguments.TryGetValue("min", out var min));
        Assert.AreEqual(0d, min);
    }

    [TestMethod]
    public void Validate_ValidRow_ReturnsNoFailures()
    {
        var validator = new RecordValidator(Bundles.Load(Bundles.Account));

        Assert.IsEmpty(validator.Validate(new Account { Name = "Contoso" }));
    }

    [TestMethod]
    public void ThrowIfInvalid_ThrowsTheFirstFailureWithItsColumn()
    {
        var validator = new RecordValidator(Bundles.Load(Bundles.Account));

        var exception = Errors.Capture(() => validator.ThrowIfInvalid(new Account { AccountNumber = "x" }));

        Assert.AreEqual(ValidationTextKeys.Validation.Required, exception.Error.Key);
        Assert.AreEqual(Account.Fields.Name, Errors.Argument(exception, ValidationFailure.FieldArgument));
    }

    [TestMethod]
    public void ThrowIfInvalid_ValidRow_DoesNotThrow()
    {
        new RecordValidator(Bundles.Load(Bundles.Account)).ThrowIfInvalid(new Account { Name = "Contoso" });
    }

    [TestMethod]
    public void Validate_TableWithoutRules_ThrowsUnknownTable()
    {
        var validator = new RecordValidator(Bundles.Load(Bundles.Account));

        var exception = Errors.Capture(() => validator.Validate(new Contact()));

        Assert.AreEqual(ValidationTextKeys.Validation.UnknownTable, exception.Error.Key);
        Assert.AreEqual(Contact.EntityLogicalName, Errors.Argument(exception, "table"));
    }

    [TestMethod]
    public void Constructor_RejectsNull()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => new RecordValidator(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => new RecordValidator(Bundles.Load(Bundles.Account), null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => new RecordValidator(Bundles.Load(Bundles.Account)).Validate(null!));
    }

    [TestMethod]
    public void Validate_EndlessLoop_StopsAtTheStatementLimit()
    {
        var exception = Run("while (true) {}", Tight);

        AssertFailed(exception, "script.run");
        Assert.IsInstanceOfType<StatementsCountOverflowException>(exception.InnerException);
    }

    [TestMethod]
    public void Validate_EndlessLoop_StopsAtTheTimeout()
    {
        var limits = new ValidationLimits(TimeSpan.FromMilliseconds(200), int.MaxValue, 16, 32L * 1024 * 1024, TimeSpan.FromMilliseconds(100));

        var exception = Run("while (true) {}", limits);

        AssertFailed(exception, "script.run");
        Assert.IsInstanceOfType<TimeoutException>(exception.InnerException);
    }

    [TestMethod]
    public void Validate_DeepRecursion_StopsAtTheRecursionLimit()
    {
        var exception = Run("function f(n) { return f(n + 1); } return f(0);", Tight);

        AssertFailed(exception, "script.run");
        Assert.IsInstanceOfType<RecursionDepthOverflowException>(exception.InnerException);
    }

    [TestMethod]
    public void Validate_UnboundedAllocation_StopsAtTheMemoryLimit()
    {
        var limits = new ValidationLimits(TimeSpan.FromSeconds(5), int.MaxValue, 16, 4L * 1024 * 1024, TimeSpan.FromMilliseconds(100));

        var exception = Run("var a = []; while (true) { a.push('x'.repeat(1000)); }", limits);

        AssertFailed(exception, "script.run");
        Assert.IsInstanceOfType<MemoryLimitExceededException>(exception.InnerException);
    }

    [TestMethod]
    public void Validate_CatastrophicRegularExpression_StopsAtTheRegexTimeout()
    {
        var exception = Run("return /^(a+)+$/.test('aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaab') ? 'x' : 'y';", Tight);

        AssertFailed(exception, "script.run");
        Assert.IsInstanceOfType<RegexMatchTimeoutException>(exception.InnerException);
    }

    [TestMethod]
    public void Validate_RuleThrows_FailsWithTheScriptError()
    {
        var exception = Run("throw new TypeError('boom');", ValidationLimits.Default);

        AssertFailed(exception, "script.run");
        Assert.IsInstanceOfType<JavaScriptException>(exception.InnerException);
    }

    [TestMethod]
    public void Validate_InvalidRecordJson_FailsWithTheScriptError()
    {
        var validator = new RecordValidator(Bundles.Load(Bundles.Account));

        var exception = Errors.Capture(() => validator.Validate(Account.EntityLogicalName, "{"));

        AssertFailed(exception, "script.run");
    }

    [TestMethod]
    public void Validate_SyntaxError_FailsAsInvalidScript()
    {
        var validator = new RecordValidator(ValidationScript.FromSource("var = ;"));

        var exception = Errors.Capture(() => validator.Validate(new Account()));

        AssertFailed(exception, "script.invalid");
        Assert.IsNotNull(exception.InnerException);
    }

    [TestMethod]
    public void Validate_MissingResource_FailsAsMissing()
    {
        var validator = new RecordValidator(ValidationScript.FromEmbeddedResource(typeof(Bundles).Assembly, "missing.js"));

        var exception = Errors.Capture(() => validator.Validate(new Account()));

        AssertFailed(exception, "resource.missing");
    }

    [TestMethod]
    [DataRow("var x = 1;")]
    [DataRow("globalThis.d365Validation = 1;")]
    [DataRow("globalThis.d365Validation = { validate: 1 };")]
    public void Validate_WithoutTheGlobalFunction_FailsAsMissingGlobal(string source)
    {
        var validator = new RecordValidator(ValidationScript.FromSource(source));

        var exception = Errors.Capture(() => validator.Validate(new Account()));

        AssertFailed(exception, "global.missing");
    }

    [TestMethod]
    [DataRow("return 1;", "result.notString")]
    [DataRow("return '1';", "result.notObject")]
    [DataRow("return '{}';", "result.version")]
    [DataRow("return '{\"version\":2,\"known\":true,\"failures\":[]}';", "result.version")]
    [DataRow("return '{\"version\":1,\"known\":true}';", "result.failures")]
    [DataRow("return '{\"version\":1,\"known\":true,\"failures\":[1]}';", "failure.notObject")]
    [DataRow("return '{\"version\":1,\"known\":true,\"failures\":[{\"key\":\"a.b\"}]}';", "failure.args")]
    [DataRow("return '{\"version\":1,\"known\":true,\"failures\":[{\"key\":\"\",\"args\":{}}]}';", "failure.keyOrField")]
    [DataRow("return '{\"version\":1,\"known\":true,\"failures\":[{\"key\":1,\"args\":{}}]}';", "failure.keyOrField")]
    [DataRow("return '{\"version\":1,\"known\":true,\"failures\":[{\"key\":\"a.b\",\"args\":{},\"field\":1}]}';", "failure.keyOrField")]
    [DataRow("return '{\"version\":1,\"known\":true,\"failures\":[{\"key\":\"a.b\",\"args\":{\"a-b\":1}}]}';", "failure.argName")]
    [DataRow("return '{\"version\":1,\"known\":true,\"failures\":[{\"key\":\"a.b\",\"args\":{\"a\":{}}}]}';", "failure.argValue")]
    public void Validate_ResultOutsideTheContract_FailsWithAReason(string body, string reason)
    {
        AssertFailed(Run(body, ValidationLimits.Default), reason);
    }

    [TestMethod]
    public void Validate_KnownFalseOrMissing_IsAnUnknownTable()
    {
        var exception = Run("return '{\"version\":1,\"failures\":[]}';", ValidationLimits.Default);

        Assert.AreEqual(ValidationTextKeys.Validation.UnknownTable, exception.Error.Key);
    }

    [TestMethod]
    public void Validate_PassesTableAndRecordAndReadsEveryArgumentType()
    {
        const string Body =
            "return JSON.stringify({ version: 1, known: true, failures: [" +
            "{ key: 'a.b', args: { table: t, record: r, n: 1.5, yes: true, no: false, nothing: null } }," +
            "{ key: 'c.d', args: {}, field: 'name' }] });";
        var validator = new RecordValidator(Script(Body));

        var failures = validator.Validate(new Account { Name = "x" });

        Assert.HasCount(2, failures);
        var first = failures[0];
        Assert.AreEqual("a.b", first.Key.Value);
        Assert.IsNull(first.Field);
        Assert.IsTrue(first.Arguments.TryGetValue("table", out var table));
        Assert.AreEqual(Account.EntityLogicalName, table);
        Assert.IsTrue(first.Arguments.TryGetValue("record", out var record));
        Assert.AreEqual("{\"name\":\"x\"}", record);
        Assert.IsTrue(first.Arguments.TryGetValue("n", out var number));
        Assert.AreEqual(1.5d, number);
        Assert.IsTrue(first.Arguments.TryGetValue("yes", out var yes));
        Assert.AreEqual(true, yes);
        Assert.IsTrue(first.Arguments.TryGetValue("no", out var no));
        Assert.AreEqual(false, no);
        Assert.IsTrue(first.Arguments.TryGetValue("nothing", out var nothing));
        Assert.IsNull(nothing);
        Assert.AreEqual("name", failures[1].Field);
    }

    [TestMethod]
    public void Validate_EveryCallGetsAFreshEngine()
    {
        const string Body = "globalThis.calls = (globalThis.calls || 0) + 1; " +
            "return JSON.stringify({ version: 1, known: true, failures: [{ key: 'a.b', args: { calls: globalThis.calls } }] });";
        var validator = new RecordValidator(Script(Body));

        validator.Validate(new Account());
        var second = validator.Validate(new Account());

        Assert.IsTrue(second[0].Arguments.TryGetValue("calls", out var calls));
        Assert.AreEqual(1d, calls);
    }

    private static ValidationScript Script(string body) =>
        ValidationScript.FromSource("globalThis.d365Validation = { validate: function (t, r) { " + body + " } };");

    private static D365Exception Run(string body, ValidationLimits limits)
    {
        var validator = new RecordValidator(Script(body), limits);
        return Errors.Capture(() => validator.Validate(new Account()));
    }

    private static void AssertFailed(D365Exception exception, string reason)
    {
        Assert.AreEqual(ValidationTextKeys.Validation.ScriptFailed, exception.Error.Key);
        Assert.AreEqual(reason, Errors.Argument(exception, "reason"));
    }
}
