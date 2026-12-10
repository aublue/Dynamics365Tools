// SPDX-License-Identifier: MIT

using System;
using Acme.Model;
using D365Tools.Testing;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Microsoft.Xrm.Sdk;

namespace D365Tools.Runtime.Plugins.Tests;

[TestClass]
public sealed class PluginContextExtensionsTests
{
    private static EntityReference AccountReference() => new EntityReference(Account.EntityLogicalName, Guid.NewGuid());

    [TestMethod]
    public void GetTarget_EarlyBoundRow_IsReturnedAsIs()
    {
        var target = new Account { Id = Guid.NewGuid(), Name = "n" };
        var context = Contexts.AccountUpdate(target).Build();

        Assert.AreSame(target, context.GetTarget<Account>());
    }

    [TestMethod]
    public void GetTarget_LateBoundRow_IsConvertedAndSharesItsColumns()
    {
        var row = new Entity(Account.EntityLogicalName, Guid.NewGuid());
        row.Attributes[Account.Fields.Name] = "late";
        var context = new PluginContextBuilder().Target(row).Build();

        var target = context.GetTarget<Account>();
        target.Description = "set by plug-in";

        Assert.AreEqual("late", target.Name);
        Assert.AreEqual(row.Id, target.Id);
        Assert.AreEqual("set by plug-in", row.Attributes[Account.Fields.Description]);
    }

    [TestMethod]
    public void GetTarget_Missing_ThrowsKeyed()
    {
        var context = new PluginContextBuilder().Build();

        Assert.AreEqual("plugin.target.missing", Errors.Capture(() => context.GetTarget<Account>()).ErrorCode);
    }

    [TestMethod]
    public void GetTarget_Reference_ThrowsNotRow()
    {
        var context = new PluginContextBuilder().Target(AccountReference()).Build();

        Assert.AreEqual("plugin.target.notRow", Errors.Capture(() => context.GetTarget<Account>()).ErrorCode);
    }

    [TestMethod]
    public void GetTarget_OtherTable_ThrowsWrongTable()
    {
        var context = new PluginContextBuilder().Target(new Entity(Contact.EntityLogicalName, Guid.NewGuid())).Build();

        var exception = Errors.Capture(() => context.GetTarget<Account>());

        Assert.AreEqual("plugin.target.wrongTable", exception.ErrorCode);
        Assert.AreEqual("account", Errors.Argument(exception, "expected"));
        Assert.AreEqual("contact", Errors.Argument(exception, "actual"));
    }

    [TestMethod]
    public void TryGetTarget_Row_ReturnsTrue()
    {
        var context = Contexts.AccountUpdate().Build();

        Assert.IsTrue(context.TryGetTarget<Account>(out var target));
        Assert.AreEqual("New name", target!.Name);
    }

    [TestMethod]
    public void TryGetTarget_MissingOrReference_ReturnsFalse()
    {
        Assert.IsFalse(new PluginContextBuilder().Build().TryGetTarget<Account>(out var none));
        Assert.IsNull(none);
        Assert.IsFalse(new PluginContextBuilder().Target(AccountReference()).Build().TryGetTarget<Account>(out var reference));
        Assert.IsNull(reference);
    }

    [TestMethod]
    public void TryGetTarget_OtherTable_Throws()
    {
        var context = new PluginContextBuilder().Target(new Entity(Contact.EntityLogicalName)).Build();

        Assert.AreEqual("plugin.target.wrongTable", Errors.Capture(() => context.TryGetTarget<Account>(out _)).ErrorCode);
    }

    [TestMethod]
    public void GetTargetReference_FromReferenceOrRow()
    {
        var reference = AccountReference();
        var row = new Account { Id = Guid.NewGuid() };

        Assert.AreSame(reference, new PluginContextBuilder().Target(reference).Build().GetTargetReference());
        var fromRow = Contexts.AccountUpdate(row).Build().GetTargetReference();
        Assert.AreEqual(row.Id, fromRow.Id);
        Assert.AreEqual(Account.EntityLogicalName, fromRow.LogicalName);
    }

    [TestMethod]
    public void GetTargetReference_MissingOrOtherValue_ThrowsMissing()
    {
        Assert.AreEqual("plugin.target.missing", Errors.Capture(() => new PluginContextBuilder().Build().GetTargetReference()).ErrorCode);
        var odd = new PluginContextBuilder().InputParameter("Target", 5).Build();
        Assert.AreEqual("plugin.target.missing", Errors.Capture(() => odd.GetTargetReference()).ErrorCode);
    }

    [TestMethod]
    public void GetTargetReference_Typed_ChecksTheTable()
    {
        var reference = AccountReference();
        var context = new PluginContextBuilder().Target(reference).Build();

        Assert.AreSame(reference, context.GetTargetReference<Account>());
        var exception = Errors.Capture(() => context.GetTargetReference<Contact>());
        Assert.AreEqual("plugin.target.wrongTable", exception.ErrorCode);
        Assert.AreEqual("contact", Errors.Argument(exception, "expected"));
        Assert.AreEqual("account", Errors.Argument(exception, "actual"));
    }

    [TestMethod]
    public void GetPreImage_DefaultAndNamed()
    {
        var full = new Account { Name = "full" };
        var context = Contexts.AccountUpdate().PreImage(AccountImages.Full, full).Build();

        Assert.AreEqual("Old name", context.GetPreImage<Account>().Name);
        Assert.AreSame(full, context.GetPreImage<Account>(AccountImages.Full));
    }

    [TestMethod]
    public void GetPreImage_Missing_ThrowsWithName()
    {
        var context = new PluginContextBuilder().Build();

        var exception = Errors.Capture(() => context.GetPreImage<Account>());

        Assert.AreEqual("plugin.preImage.missing", exception.ErrorCode);
        Assert.AreEqual(PluginImages.PreImage, Errors.Argument(exception, "name"));
    }

    [TestMethod]
    public void GetPreImage_OtherTable_ThrowsWithName()
    {
        var context = new PluginContextBuilder().PreImage(AccountImages.Full, new Contact()).Build();

        var exception = Errors.Capture(() => context.GetPreImage<Account>(AccountImages.Full));

        Assert.AreEqual("plugin.image.wrongTable", exception.ErrorCode);
        Assert.AreEqual(AccountImages.Full, Errors.Argument(exception, "name"));
        Assert.AreEqual("account", Errors.Argument(exception, "expected"));
        Assert.AreEqual("contact", Errors.Argument(exception, "actual"));
    }

    [TestMethod]
    public void TryGetPreImage_PresentOrAbsent()
    {
        var context = Contexts.AccountUpdate().Build();

        Assert.IsTrue(context.TryGetPreImage<Account>(out var image));
        Assert.AreEqual("Old name", image!.Name);
        Assert.IsFalse(context.TryGetPreImage<Account>(AccountImages.Full, out var absent));
        Assert.IsNull(absent);
        Assert.ThrowsExactly<ArgumentNullException>(() => context.TryGetPreImage<Account>(null!, out _));
    }

    [TestMethod]
    public void TryGetPreImage_NullImage_ReturnsFalse()
    {
        var context = new PluginContextBuilder().Configure(c => c.PreEntityImages[PluginImages.PreImage] = null!).Build();

        Assert.IsFalse(context.TryGetPreImage<Account>(out _));
    }

    [TestMethod]
    public void GetPostImage_DefaultAndNamed()
    {
        var post = new Account { Name = "post" };
        var context = Contexts.AccountUpdate().PostImage(PluginImages.PostImage, post).PostImage(AccountImages.Full, post).Build();

        Assert.AreSame(post, context.GetPostImage<Account>());
        Assert.AreSame(post, context.GetPostImage<Account>(AccountImages.Full));
        Assert.IsTrue(context.TryGetPostImage<Account>(out var image));
        Assert.AreSame(post, image);
    }

    [TestMethod]
    public void GetPostImage_MissingOrOtherTable_ThrowsKeyed()
    {
        var context = new PluginContextBuilder().PostImage(AccountImages.Full, new Contact()).Build();

        var missing = Errors.Capture(() => context.GetPostImage<Account>());
        Assert.AreEqual("plugin.postImage.missing", missing.ErrorCode);
        Assert.AreEqual(PluginImages.PostImage, Errors.Argument(missing, "name"));
        Assert.AreEqual("plugin.image.wrongTable", Errors.Capture(() => context.GetPostImage<Account>(AccountImages.Full)).ErrorCode);
        Assert.IsFalse(context.TryGetPostImage<Account>(out var absent));
        Assert.IsNull(absent);
    }

    [TestMethod]
    public void GetMerged_OverlaysTheTargetOnThePreImage()
    {
        var target = new Account { Id = Guid.NewGuid(), Name = "New name" };
        var context = Contexts.AccountUpdate(target).Build();

        var merged = context.GetMerged<Account>();

        Assert.AreEqual("New name", merged.Name);
        Assert.AreEqual("A-1", merged.AccountNumber);
        Assert.AreEqual(target.Id, merged.Id);
        Assert.AreNotSame(target, merged);
        merged.Description = "only merged";
        Assert.IsFalse(target.Contains(Account.Fields.Description));
    }

    [TestMethod]
    public void GetMerged_TargetIdWinsOverTheImageId()
    {
        var targetId = Guid.NewGuid();
        var context = new PluginContextBuilder()
            .Target(new Account { Id = targetId })
            .PreImage(PluginImages.PreImage, new Account { Id = Guid.NewGuid() })
            .Build();

        Assert.AreEqual(targetId, context.GetMerged<Account>().Id);
    }

    [TestMethod]
    public void GetMerged_TargetWithoutId_TakesTheImageId()
    {
        var imageId = Guid.NewGuid();
        var context = new PluginContextBuilder()
            .Target(new Account { Name = "n" })
            .PreImage(AccountImages.Full, new Account { Id = imageId, AccountNumber = "7" })
            .Build();

        var merged = context.GetMerged<Account>(AccountImages.Full);

        Assert.AreEqual(imageId, merged.Id);
        Assert.AreEqual("7", merged.AccountNumber);
        Assert.AreEqual("n", merged.Name);
    }

    [TestMethod]
    public void GetMerged_MissingParts_ThrowKeyed()
    {
        var noImage = new PluginContextBuilder().Target(new Account()).Build();

        Assert.AreEqual("plugin.preImage.missing", Errors.Capture(() => noImage.GetMerged<Account>()).ErrorCode);
        Assert.AreEqual("plugin.target.missing", Errors.Capture(() => new PluginContextBuilder().Build().GetMerged<Account>()).ErrorCode);
    }

    [TestMethod]
    public void GetInput_TypedValue()
    {
        var context = new PluginContextBuilder().InputParameter("acme_Count", 3).Build();

        Assert.AreEqual(3, context.GetInput<int>("acme_Count"));
        Assert.IsTrue(context.TryGetInput<int>("acme_Count", out var value));
        Assert.AreEqual(3, value);
    }

    [TestMethod]
    public void GetInput_MissingOrNull_ThrowsMissing()
    {
        var context = new PluginContextBuilder().InputParameter("acme_Empty", null).Build();

        var missing = Errors.Capture(() => context.GetInput<string>("acme_Name"));
        Assert.AreEqual("plugin.input.missing", missing.ErrorCode);
        Assert.AreEqual("acme_Name", Errors.Argument(missing, "name"));
        Assert.AreEqual("plugin.input.missing", Errors.Capture(() => context.GetInput<string>("acme_Empty")).ErrorCode);
        Assert.IsFalse(context.TryGetInput<string>("acme_Empty", out var value));
        Assert.IsNull(value);
    }

    [TestMethod]
    public void GetInput_OtherType_ThrowsWrongType()
    {
        var context = new PluginContextBuilder().InputParameter("acme_Count", "three").Build();

        var exception = Errors.Capture(() => context.GetInput<int>("acme_Count"));

        Assert.AreEqual("plugin.input.wrongType", exception.ErrorCode);
        Assert.AreEqual("acme_Count", Errors.Argument(exception, "name"));
        Assert.AreEqual("Int32", Errors.Argument(exception, "expected"));
        Assert.AreEqual("String", Errors.Argument(exception, "actual"));
    }

    [TestMethod]
    public void GetInput_NullArguments_Throw()
    {
        var context = new PluginContextBuilder().Build();

        Assert.ThrowsExactly<ArgumentNullException>(() => context.TryGetInput<int>(null!, out _));
        Assert.ThrowsExactly<ArgumentNullException>(() => PluginContextExtensions.TryGetInput<int>(null!, "a", out _));
        Assert.ThrowsExactly<ArgumentNullException>(() => PluginContextExtensions.GetTarget<Account>(null!));
    }

    [TestMethod]
    public void SetOutput_WritesTheParameter()
    {
        var context = new PluginContextBuilder().Build();

        context.SetOutput("acme_Score", 42);

        Assert.AreEqual(42, context.OutputParameters["acme_Score"]);
        Assert.ThrowsExactly<ArgumentNullException>(() => context.SetOutput(null!, 1));
        Assert.ThrowsExactly<ArgumentNullException>(() => PluginContextExtensions.SetOutput(null!, "a", 1));
    }
}
