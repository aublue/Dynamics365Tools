// SPDX-License-Identifier: MIT

using Acme.Model;
using Acme.Texts;
using D365Tools.Runtime.Errors;
using D365Tools.Runtime.I18n;
using D365Tools.Runtime.Plugins;

namespace Acme.Plugins;

/// <summary>
/// Reference plug-in: keeps the account number clean. It runs before the database operation, so the changes it
/// makes to the target are saved with the row and need no extra service call.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>Create and Update are separate steps of one class; the pre-image belongs to the Update step only.</item>
/// <item>The Update step is filtered, so the plug-in does not run when other columns change.</item>
/// <item>The class is partial: the registration check is generated from the attributes into it.</item>
/// <item>Rules: at most <see cref="MaximumLength"/> characters, normalised to upper case, immutable once set.</item>
/// </list>
/// </remarks>
[PluginStep(
    PluginMessage.Create,
    Account.EntityLogicalName,
    PluginStage.PreOperation,
    Name = "Account number: create",
    Description = "Normalises and checks the account number of a new account.")]
[PluginStep(
    PluginMessage.Update,
    Account.EntityLogicalName,
    PluginStage.PreOperation,
    FilteringAttributes = new[] { Account.Fields.AccountNumber },
    Name = "Account number: update",
    Description = "Normalises and checks the account number when it changes.")]
[PluginImage(PluginImages.PreImage, PluginImageType.Pre, Account.Fields.AccountNumber, Account.Fields.Name, Step = "Account number: update")]
public sealed partial class AccountNumberPlugin : ProjectPluginBase
{
    /// <summary>The longest account number the column accepts.</summary>
    public const int MaximumLength = 20;

    /// <inheritdoc />
    protected override void Execute(PluginExecution execution)
    {
        // Message, table, stage, mode and the pre-image of the Update step were checked before this method runs, by
        // the registration check generated from the attributes. Only the business condition is left: without a
        // number in the target there is nothing to do.
        var context = execution.Context;
        if (!context.Expect().ChangedAny(Account.Fields.AccountNumber).ShouldRun())
        {
            return;
        }

        var target = context.GetTarget<Account>();

        var isUpdate = context.MessageName == PluginMessage.Update;
        var merged = isUpdate ? context.GetMerged<Account>() : target;
        var name = merged.Name ?? string.Empty;
        var number = (target.AccountNumber ?? string.Empty).Trim().ToUpperInvariant();

        var before = isUpdate ? context.GetPreImage<Account>().AccountNumber : null;
        Check(name, before, number);

        target.AccountNumber = number.Length == 0 ? null : number;
    }

    private static void Check(string name, string? before, string number)
    {
        if (number.Length > MaximumLength)
        {
            throw new D365Exception(
                TextKeys.Account.Number.TooLong,
                new TranslationArgument("name", name),
                new TranslationArgument("maximum", MaximumLength));
        }

        if (IsChange(before, number))
        {
            throw new D365Exception(TextKeys.Account.Number.ChangeNotAllowed, new TranslationArgument("name", name));
        }
    }

    private static bool IsChange(string? before, string after)
    {
        return !string.IsNullOrEmpty(before) && before != after;
    }
}
