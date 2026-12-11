// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.CommandLine;
using System.CommandLine.Parsing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using D365Tools.Connection;
using D365Tools.Connection.Profiles;
using D365Tools.Runtime.Errors;
using D365Tools.Runtime.I18n;

namespace D365Tools.Cli;

/// <summary>The <c>auth profile</c> commands: list, show, add and remove connection profiles.</summary>
internal sealed class ProfileCommands
{
    private static readonly string[] _environmentTypes = Enum.GetValues<EnvironmentType>().Select(CliJson.Name).ToArray();
    private static readonly string[] _kinds = Enum.GetValues<AuthenticationKind>().Select(CliJson.Name).ToArray();

    private readonly IConnectionProfileStore _store;
    private readonly CommandRunner _runner;

    private readonly Argument<string> _name = new("name") { Description = "The profile name." };
    private readonly Option<Uri> _url = new("--url")
    {
        Description = "The environment URL (https; http only with the windows kind for on-premises servers).",
        Required = true,
        CustomParser = ParseUrl,
    };
    private readonly Option<string> _type = new("--type")
    {
        Description = "The environment type.",
        DefaultValueFactory = _ => CliJson.Name(EnvironmentType.Dev),
    };

    private readonly Option<string> _kind = new("--kind") { Description = "The authentication kind.", Required = true };
    private readonly Option<string?> _tenantId = new("--tenant-id") { Description = "The tenant ID." };
    private readonly Option<string?> _clientId = new("--client-id") { Description = "The application (client) ID." };
    private readonly Option<string?> _thumbprint = new("--certificate-thumbprint") { Description = "The certificate thumbprint." };
    private readonly Option<string?> _certificatePath = new("--certificate-path") { Description = "The PKCS#12 certificate file." };
    private readonly Option<string?> _username = new("--username") { Description = "The user name or login hint; DOMAIN\\user for the windows kind." };
    private readonly Option<string?> _secretReference = new("--secret-reference") { Description = "Where the secret is read from: env:NAME or keyring:NAME. Never the secret itself." };
    private readonly Option<string?> _tokenFile = new("--token-file") { Description = "The federated token file." };
    private readonly Option<bool> _force = new("--force") { Description = "Replace an existing profile." };

    /// <summary>Creates the commands.</summary>
    /// <param name="store">The profile store.</param>
    /// <param name="runner">Binds the handlers.</param>
    public ProfileCommands(IConnectionProfileStore store, CommandRunner runner)
    {
        _store = store;
        _runner = runner;
        _type.AcceptOnlyFromAmong(_environmentTypes);
        _kind.AcceptOnlyFromAmong(_kinds);
    }

    /// <summary>Creates the <c>profile</c> command.</summary>
    /// <returns>The command with its subcommands.</returns>
    public Command Create() =>
        new("profile", "Manage connection profiles (no secrets are stored).")
        {
            List(),
            Show(),
            Add(),
            Remove(),
        };

    private Command List()
    {
        var command = new Command("list", "List the connection profiles.");
        _runner.Bind(command, ListAsync);
        return command;
    }

    private Command Show()
    {
        var command = new Command("show", "Show one connection profile.") { _name };
        _runner.Bind(command, ShowAsync);
        return command;
    }

    private Command Add()
    {
        var command = new Command("add", "Add a connection profile; secrets are given as references only.")
        {
            _name, _url, _type, _kind, _tenantId, _clientId, _thumbprint, _certificatePath, _username, _secretReference, _tokenFile, _force,
        };
        _runner.Bind(command, AddAsync);
        return command;
    }

    private Command Remove()
    {
        var command = new Command("remove", "Remove a connection profile.") { _name };
        _runner.Bind(command, RemoveAsync);
        return command;
    }

    private async Task<int> ListAsync(CommandContext context)
    {
        var profiles = await _store.ListAsync(context.CancellationToken);
        context.Output.Result(
            new ProfileListDocument([.. profiles.Select(ProfileView.From)]),
            writer => TextTable.Write(
                writer,
                ["NAME", "TYPE", "KIND", "URL"],
                [.. profiles.Select(p => (string[])[p.Name, CliJson.Name(p.EnvironmentType), CliJson.Name(p.Authentication.Kind), p.EnvironmentUrl.AbsoluteUri])]));
        return ExitCodes.Success;
    }

    private async Task<int> ShowAsync(CommandContext context)
    {
        var profile = await _store.GetAsync(context.Result.GetRequiredValue(_name), context.CancellationToken);
        context.Output.Result(new ProfileDocument(ProfileView.From(profile)), writer => WriteDetails(writer, profile));
        return ExitCodes.Success;
    }

    private async Task<int> AddAsync(CommandContext context)
    {
        var result = context.Result;
        var name = result.GetRequiredValue(_name);
        var secretReference = SecretReferences.Validate(result.GetValue(_secretReference));
        if (!result.GetValue(_force) && await Exists(name, context))
        {
            throw new D365Exception(CliKeys.ProfileExists, new TranslationArgument("name", name));
        }

        var profile = new ConnectionProfile
        {
            Name = name,
            EnvironmentUrl = result.GetRequiredValue(_url),
            EnvironmentType = Enum.Parse<EnvironmentType>(result.GetRequiredValue(_type), ignoreCase: true),
            Authentication = new AuthenticationSettings
            {
                Kind = Enum.Parse<AuthenticationKind>(result.GetRequiredValue(_kind), ignoreCase: true),
                TenantId = result.GetValue(_tenantId),
                ClientId = result.GetValue(_clientId),
                CertificateThumbprint = result.GetValue(_thumbprint),
                CertificatePath = result.GetValue(_certificatePath),
                Username = result.GetValue(_username),
                SecretReference = secretReference,
                TokenFilePath = result.GetValue(_tokenFile),
            },
        };
        await _store.SaveAsync(profile, context.CancellationToken);
        context.Output.Result(new ProfileDocument(ProfileView.From(profile)));
        return ExitCodes.Success;
    }

    private async Task<int> RemoveAsync(CommandContext context)
    {
        var name = context.Result.GetRequiredValue(_name);
        if (!await _store.DeleteAsync(name, context.CancellationToken))
        {
            throw new D365Exception(ConnectionErrorKeys.ProfileNotFound, new TranslationArgument("name", name));
        }

        context.Output.Result(new ProfileRemovedDocument(name));
        return ExitCodes.Success;
    }

    private async Task<bool> Exists(string name, CommandContext context)
    {
        var profiles = await _store.ListAsync(context.CancellationToken);
        return profiles.Any(profile => string.Equals(profile.Name, name, StringComparison.OrdinalIgnoreCase));
    }

    private static Uri? ParseUrl(ArgumentResult result)
    {
        var text = result.Tokens[0].Value;
        if (Uri.TryCreate(text, UriKind.Absolute, out var url))
        {
            return url;
        }

        result.AddError("The environment URL must be an absolute URL.");
        return null;
    }

    private static void WriteDetails(TextWriter writer, ConnectionProfile profile)
    {
        var view = ProfileView.From(profile);
        (string Label, string? Value)[] lines =
        [
            ("name", view.Name),
            ("url", view.EnvironmentUrl),
            ("type", view.EnvironmentType),
            ("kind", view.Authentication.Kind),
            ("tenant-id", view.Authentication.TenantId),
            ("client-id", view.Authentication.ClientId),
            ("certificate-thumbprint", view.Authentication.CertificateThumbprint),
            ("certificate-path", view.Authentication.CertificatePath),
            ("username", view.Authentication.Username),
            ("secret-reference", view.Authentication.SecretReference),
            ("token-file", view.Authentication.TokenFilePath),
        ];
        foreach (var (label, value) in lines.Where(line => line.Value is not null))
        {
            writer.WriteLine($"{label + ":",-24}{value}");
        }
    }
}
