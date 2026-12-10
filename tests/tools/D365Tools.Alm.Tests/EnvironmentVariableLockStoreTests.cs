// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using D365Tools.Alm.Locking;
using D365Tools.Alm.Tests.TestSupport;
using D365Tools.Registration;
using D365Tools.Runtime.Errors;
using Microsoft.PowerPlatform.Dataverse.Client;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Messages;
using Microsoft.Xrm.Sdk.Query;
using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace D365Tools.Alm.Tests;

[TestClass]
public sealed class EnvironmentVariableLockStoreTests
{
    private static readonly Guid _definitionId = Guid.Parse("aaaaaaaa-0000-0000-0000-000000000001");
    private static readonly Guid _rowId = Guid.Parse("bbbbbbbb-0000-0000-0000-000000000002");
    private static readonly LockState _state = new("agent-a", DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch.AddMinutes(5));

    private readonly IOrganizationServiceAsync2 _service = Crm.Service();

    private EnvironmentVariableLockStore Store()
    {
        _service.Answer("environmentvariabledefinition", new Entity("environmentvariabledefinition", _definitionId));
        return new EnvironmentVariableLockStore(_service, "dvt_DeploymentLock");
    }

    [TestMethod]
    public async Task Read_WithoutValueRow_IsFree_AndLooksUpTheDefinitionByName()
    {
        var store = Store();
        _service.Answer("environmentvariablevalue");

        Assert.IsNull(await store.ReadAsync(CancellationToken.None));

        var definition = _service.Queries("environmentvariabledefinition").Single();
        Assert.AreEqual("dvt_DeploymentLock", definition.Condition("schemaname").Values[0]);
        Assert.AreEqual(ConditionOperator.Equal, definition.Condition("schemaname").Operator);
        Assert.AreEqual(1, definition.TopCount);
        CollectionAssert.AreEqual(new[] { "environmentvariabledefinitionid" }, definition.ColumnSet.Columns);
        var value = _service.Queries("environmentvariablevalue").Single();
        Assert.AreEqual(_definitionId, value.Condition("environmentvariabledefinitionid").Values[0]);
        Assert.AreEqual(ConditionOperator.Equal, value.Condition("environmentvariabledefinitionid").Operator);
        Assert.AreEqual(1, value.TopCount);
        CollectionAssert.AreEqual(new[] { "value" }, value.ColumnSet.Columns);
    }

    [TestMethod]
    public async Task Read_ValueRow_GivesStateAndIdWithRowVersion_AndCachesTheDefinition()
    {
        var store = Store();
        _service.Answer("environmentvariablevalue", new Entity("environmentvariablevalue", _rowId) { RowVersion = "42", ["value"] = _state.Serialize() });

        var first = await store.ReadAsync(CancellationToken.None);
        await store.ReadAsync(CancellationToken.None);

        Assert.AreEqual(new StoredLock(_state, _rowId.ToString("D") + "|42"), first);
        Assert.AreEqual(1, _service.Queries("environmentvariabledefinition").Count);
    }

    [TestMethod]
    public async Task MissingDefinition_IsAKeyedError()
    {
        _service.Answer("environmentvariabledefinition");
        var store = new EnvironmentVariableLockStore(_service, "dvt_Missing");

        var error = await Assert.ThrowsExactlyAsync<D365Exception>(() => store.ReadAsync(CancellationToken.None));

        Assert.AreEqual("alm.lock.variableMissing", error.ErrorCode);
        Assert.AreEqual("dvt_Missing", error.Argument("name"));
    }

    [TestMethod]
    public async Task Create_UsesTheIdDerivedFromTheDefinition()
    {
        var store = Store();

        Assert.IsTrue(await store.TryCreateAsync(_state, CancellationToken.None));

        var target = _service.Executed<CreateRequest>().Single().Target;
        Assert.AreEqual("environmentvariablevalue", target.LogicalName);
        Assert.AreEqual(DeterministicId.Create("lock:" + _definitionId.ToString("D")), target.Id);
        Assert.AreEqual(new EntityReference("environmentvariabledefinition", _definitionId), target["environmentvariabledefinitionid"]);
        Assert.AreEqual("dvt_DeploymentLock", target["schemaname"]);
        Assert.AreEqual(_state.Serialize(), target["value"]);
    }

    [TestMethod]
    public async Task Create_LosingTheRace_IsFalse()
    {
        var store = Store();
        _service.ExecuteAsync(Arg.Any<CreateRequest>(), Arg.Any<CancellationToken>()).ThrowsAsync(Crm.Fault(unchecked((int)0x80040237)));

        Assert.IsFalse(await store.TryCreateAsync(_state, CancellationToken.None));
    }

    [TestMethod]
    public async Task Create_OtherFault_IsRethrown()
    {
        var store = Store();
        _service.ExecuteAsync(Arg.Any<CreateRequest>(), Arg.Any<CancellationToken>()).ThrowsAsync(Crm.Fault(unchecked((int)0x80060882)));

        await Assert.ThrowsExactlyAsync<System.ServiceModel.FaultException<OrganizationServiceFault>>(() => store.TryCreateAsync(_state, CancellationToken.None));
    }

    [TestMethod]
    public async Task Create_OtherException_IsRethrown()
    {
        var store = Store();
        _service.ExecuteAsync(Arg.Any<CreateRequest>(), Arg.Any<CancellationToken>()).ThrowsAsync(new InvalidOperationException());

        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => store.TryCreateAsync(_state, CancellationToken.None));
    }

    [TestMethod]
    public async Task Replace_UpdatesOnlyWhenTheRowVersionMatches()
    {
        var store = Store();

        Assert.IsTrue(await store.TryReplaceAsync(_state, _rowId.ToString("D") + "|42", CancellationToken.None));

        var request = _service.Executed<UpdateRequest>().Single();
        Assert.AreEqual(ConcurrencyBehavior.IfRowVersionMatches, request.ConcurrencyBehavior);
        Assert.AreEqual("environmentvariablevalue", request.Target.LogicalName);
        Assert.AreEqual(_rowId, request.Target.Id);
        Assert.AreEqual("42", request.Target.RowVersion);
        Assert.AreEqual(_state.Serialize(), request.Target["value"]);
    }

    [TestMethod]
    [DataRow(unchecked((int)0x80060882))]
    [DataRow(unchecked((int)0x80040217))]
    public async Task Replace_LosingTheRace_IsFalse(int code)
    {
        var store = Store();
        _service.ExecuteAsync(Arg.Any<UpdateRequest>(), Arg.Any<CancellationToken>()).ThrowsAsync(Crm.Fault(code));

        Assert.IsFalse(await store.TryReplaceAsync(_state, _rowId.ToString("D") + "|42", CancellationToken.None));
    }

    [TestMethod]
    public async Task Replace_DuplicateFault_IsRethrown()
    {
        var store = Store();
        _service.ExecuteAsync(Arg.Any<UpdateRequest>(), Arg.Any<CancellationToken>()).ThrowsAsync(Crm.Fault(unchecked((int)0x80040237)));

        await Assert.ThrowsExactlyAsync<System.ServiceModel.FaultException<OrganizationServiceFault>>(() => store.TryReplaceAsync(_state, _rowId.ToString("D") + "|1", CancellationToken.None));
    }

    [TestMethod]
    public async Task Delete_DeletesOnlyWhenTheRowVersionMatches()
    {
        var store = Store();

        Assert.IsTrue(await store.TryDeleteAsync(_rowId.ToString("D") + "|42", CancellationToken.None));

        var request = _service.Executed<DeleteRequest>().Single();
        Assert.AreEqual(ConcurrencyBehavior.IfRowVersionMatches, request.ConcurrencyBehavior);
        Assert.AreEqual("environmentvariablevalue", request.Target.LogicalName);
        Assert.AreEqual(_rowId, request.Target.Id);
        Assert.AreEqual("42", request.Target.RowVersion);
    }

    [TestMethod]
    [DataRow(unchecked((int)0x80060882))]
    [DataRow(unchecked((int)0x80040217))]
    public async Task Delete_LosingTheRace_IsFalse(int code)
    {
        var store = Store();
        _service.ExecuteAsync(Arg.Any<DeleteRequest>(), Arg.Any<CancellationToken>()).ThrowsAsync(Crm.Fault(code));

        Assert.IsFalse(await store.TryDeleteAsync(_rowId.ToString("D") + "|42", CancellationToken.None));
    }

    [TestMethod]
    public async Task Delete_DuplicateFault_IsRethrown()
    {
        var store = Store();
        _service.ExecuteAsync(Arg.Any<DeleteRequest>(), Arg.Any<CancellationToken>()).ThrowsAsync(Crm.Fault(unchecked((int)0x80040237)));

        await Assert.ThrowsExactlyAsync<System.ServiceModel.FaultException<OrganizationServiceFault>>(() => store.TryDeleteAsync(_rowId.ToString("D") + "|1", CancellationToken.None));
    }

    [TestMethod]
    public void Factory_CreatesAnEnvironmentVariableStore() =>
        Assert.IsInstanceOfType<EnvironmentVariableLockStore>(new EnvironmentVariableLockStoreFactory().Create(_service, "dvt_DeploymentLock"));

    [TestMethod]
    public async Task Factory_PassesTheVariableName()
    {
        _service.Answer("environmentvariabledefinition");

        var error = await Assert.ThrowsExactlyAsync<D365Exception>(() => new EnvironmentVariableLockStoreFactory().Create(_service, "dvt_Named").ReadAsync(CancellationToken.None));

        Assert.AreEqual("dvt_Named", error.Argument("name"));
    }
}
