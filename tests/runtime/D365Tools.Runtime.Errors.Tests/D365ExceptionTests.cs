// SPDX-License-Identifier: MIT

using System;
using D365Tools.Runtime.I18n;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace D365Tools.Runtime.Errors.Tests;

[TestClass]
public sealed class D365ExceptionTests
{
    private static readonly TranslationKey Required = new("validation.required");

    [TestMethod]
    public void Constructor_Error_MessageIsErrorCode()
    {
        var error = new D365Error(Required);

        var exception = new D365Exception(error);

        Assert.AreSame(error, exception.Error);
        Assert.AreEqual("validation.required", exception.ErrorCode);
        Assert.AreEqual("validation.required", exception.Message);
        Assert.IsNull(exception.InnerException);
    }

    [TestMethod]
    public void Constructor_InnerException_IsKept()
    {
        var inner = new InvalidOperationException("platform detail");

        var exception = new D365Exception(new D365Error(Required), inner);

        Assert.AreSame(inner, exception.InnerException);
        Assert.AreEqual("validation.required", exception.Message);
    }

    [TestMethod]
    public void Constructor_KeyAndArguments_CreatesError()
    {
        var exception = new D365Exception(Required, new TranslationArgument("field", "Name"));

        Assert.AreEqual(Required, exception.Error.Key);
        Assert.IsTrue(exception.Error.Arguments.TryGetValue("field", out var field));
        Assert.AreEqual("Name", field);
    }

    [TestMethod]
    public void Constructor_NullError_ThrowsArgumentNull()
    {
        var exception = Assert.ThrowsExactly<ArgumentNullException>(() => new D365Exception((D365Error)null!));

        Assert.AreEqual("error", exception.ParamName);
    }

    [TestMethod]
    public void Throwing_CanBeCaughtByErrorCode()
    {
        var caught = Assert.ThrowsExactly<D365Exception>(() => throw new D365Exception(Required));

        Assert.AreEqual(Required, caught.Error.Key);
    }
}
