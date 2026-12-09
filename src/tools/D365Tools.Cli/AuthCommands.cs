// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.CommandLine;
using System.Threading.Tasks;
using D365Tools.Connection;
using D365Tools.Connection.Authentication;
using D365Tools.Connection.Dataverse;
using D365Tools.Connection.Profiles;
using D365Tools.Connection.Tokens;
using D365Tools.Runtime.Errors;
using D365Tools.Runtime.I18n;
using Microsoft.Crm.Sdk.Messages;

namespace D365Tools.Cli;

/// <summary>The <c>auth</c> commands: profiles, sign-in and the WhoAmI check.</summary>
internal sealed class AuthCommands
{
    private readonly ProfileCommands _profiles;
    private readonly IConnectionProfileStore _store;
    private readonly ITokenProviderFactory _tokens;
    private readonly IDataverseConnectionFactory _connections;
    private readonly CommandRunner _runner;

    private readonly Argument<string> _loginProfile = new("profile") { Description = "The profile name." };
    private readonly Argument<string> _whoAmIProfile = new("profile") { Description = "The profile name." };

    /// <summary>Creates the commands.</summary>
    /// <param name="profiles">The profile commands.</param>
    /// <param name="store">The profile store.</param>
    /// <param name="tokens">Creates token providers.</param>
    /// <param name="connections">Creates Dataverse connections.</param>
    /// <param name="runner">Binds the handlers.</param>
    public AuthCommands(
        ProfileCommands profiles,
        IConnectionProfileStore store,
        ITokenProviderFactory tokens,
        IDataverseConnectionFactory connections,
        CommandRunner runner)
    {
        _profiles = profiles;
        _store = store;
        _tokens = tokens;
        _connections = connections;
        _runner = runner;
    }

    /// <summary>Creates the <c>auth</c> command.</summary>
    /// <returns>The command with its subcommands.</returns>
    public Command Create()
    {
        var login = new Command("login", "Sign in with a profile and cache the token.") { _loginProfile };
        _runner.Bind(login, LoginAsync);
        var whoAmI = new Command("whoami", "Run WhoAmI against the environment of a profile.") { _whoAmIProfile };
        _runner.Bind(whoAmI, WhoAmIAsync);
        return new Command("auth", "Connection profiles and sign-in.") { _profiles.Create(), login, whoAmI };
    }

    private async Task<int> LoginAsync(CommandContext context)
    {
        var profile = await _store.GetAsync(context.Result.GetRequiredValue(_loginProfile), context.CancellationToken);
        var provider = await _tokens.CreateAsync(profile, context.CancellationToken);
        var token = await provider.GetTokenAsync([DataverseScope.For(profile.EnvironmentUrl)], context.CancellationToken);
        context.Output.Detail(
            CliKeys.SignedIn,
            new TranslationArgument("name", profile.Name),
            new TranslationArgument("expiresOn", token.ExpiresOn.ToString("O", System.Globalization.CultureInfo.InvariantCulture)));
        context.Output.Result(new LoginDocument(profile.Name, token.ExpiresOn));
        return ExitCodes.Success;
    }

    private async Task<int> WhoAmIAsync(CommandContext context)
    {
        var profile = await _store.GetAsync(context.Result.GetRequiredValue(_whoAmIProfile), context.CancellationToken);
        var response = await ExecuteWhoAmIAsync(profile, context);
        context.Output.Result(
            new WhoAmIDocument(profile.Name, response.UserId, response.BusinessUnitId, response.OrganizationId),
            writer =>
            {
                writer.WriteLine($"{"user-id:",-20}{response.UserId}");
                writer.WriteLine($"{"business-unit-id:",-20}{response.BusinessUnitId}");
                writer.WriteLine($"{"organization-id:",-20}{response.OrganizationId}");
            });
        return ExitCodes.Success;
    }

    private async Task<WhoAmIResponse> ExecuteWhoAmIAsync(ConnectionProfile profile, CommandContext context)
    {
        try
        {
            using var connection = await _connections.ConnectAsync(profile, ConnectionRequest.ReadOnly, context.CancellationToken);
            context.Output.Detail(CliKeys.Connected, new TranslationArgument("host", profile.EnvironmentUrl.Host));
            return (WhoAmIResponse)await connection.Service.ExecuteAsync(new WhoAmIRequest(), context.CancellationToken);
        }
        catch (Exception exception) when (exception is not (D365Exception or OperationCanceledException))
        {
            throw new D365Exception(
                new D365Error(ConnectionErrorKeys.DataverseConnectFailed, new TranslationArgument("host", profile.EnvironmentUrl.Host)),
                exception);
        }
    }
}

/// <summary>Result of <c>auth login</c>.</summary>
/// <param name="Profile">The profile name.</param>
/// <param name="ExpiresOn">When the token expires.</param>
internal sealed record LoginDocument(string Profile, DateTimeOffset ExpiresOn);

/// <summary>Result of <c>auth whoami</c>.</summary>
/// <param name="Profile">The profile name.</param>
/// <param name="UserId">The calling user.</param>
/// <param name="BusinessUnitId">The business unit of the user.</param>
/// <param name="OrganizationId">The organization.</param>
internal sealed record WhoAmIDocument(string Profile, Guid UserId, Guid BusinessUnitId, Guid OrganizationId);
