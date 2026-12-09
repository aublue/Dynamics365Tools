// SPDX-License-Identifier: AGPL-3.0-only
using System;
using Microsoft.PowerPlatform.Dataverse.Client;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;
using S4.EarlyBound;

namespace S4.Client;

public sealed class AccountReader
{
    private readonly IOrganizationService _service;

    // ServiceClient implements IOrganizationService: the same early-bound type is used from the client side.
    public AccountReader(ServiceClient client) : this((IOrganizationService)client) { }

    public AccountReader(IOrganizationService service)
    {
        ArgumentNullException.ThrowIfNull(service);
        _service = service;
    }

    public Account? Get(Guid id)
    {
        var query = new QueryExpression(Account.EntityLogicalName)
        {
            ColumnSet = new ColumnSet(Account.Fields.Name, Account.Fields.Revenue),
            Criteria = { Conditions = { new ConditionExpression(Account.Fields.AccountId, ConditionOperator.Equal, id) } },
        };
        var result = _service.RetrieveMultiple(query);
        return result.Entities.Count == 0 ? null : result.Entities[0].ToEntity<Account>();
    }
}
