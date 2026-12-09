// SPDX-License-Identifier: AGPL-3.0-only
using System;
using System.Diagnostics.CodeAnalysis;
using Microsoft.Xrm.Sdk;
using S4.EarlyBound;

namespace S4.Plugin;

// Modern-C# feature probe: record + init, required, pattern matching, file-scoped namespace, nullable attributes.
public sealed record ValidationResult
{
    public required bool IsValid { get; init; }
    public string? ErrorKey { get; init; }
}

public sealed class AccountPlugin : IPlugin
{
    public void Execute(IServiceProvider serviceProvider)
    {
        if (serviceProvider is null) throw new ArgumentNullException(nameof(serviceProvider));
        var context = (IPluginExecutionContext)serviceProvider.GetService(typeof(IPluginExecutionContext))!;

        if (context.InputParameters.TryGetValue("Target", out var t) && t is Entity { LogicalName: Account.EntityLogicalName } target)
        {
            var account = target.ToEntity<Account>();
            var result = Validate(account);
            if (!result.IsValid)
            {
                throw new InvalidPluginExecutionException(result.ErrorKey);
            }
            if (account.Name is { } name)
            {
                account.Name = name.Trim();
                target[Account.Fields.Name] = account.Name;
            }
        }
    }

    public static ValidationResult Validate(Account account)
    {
        if (account is null) throw new ArgumentNullException(nameof(account));
        return account.Revenue switch
        {
            { Value: < 0 } => new ValidationResult { IsValid = false, ErrorKey = "account.revenue.negative" },
            _ => new ValidationResult { IsValid = true },
        };
    }

    public static bool TryGetName(Account account, [NotNullWhen(true)] out string? name)
    {
        name = account.Name;
        return !string.IsNullOrWhiteSpace(name);
    }
}
