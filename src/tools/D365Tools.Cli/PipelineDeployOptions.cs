// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.CommandLine;
using System.Linq;
using D365Tools.Connection.Profiles;
using D365Tools.Runtime.Errors;
using D365Tools.Runtime.I18n;

namespace D365Tools.Cli;

/// <summary>
/// The pipeline mode of <c>solution deploy</c>: a managed zip is imported into Test or Production with a federated
/// (workload identity) credential given entirely on the command line. No stored profile, no prompt, no lock.
/// </summary>
internal sealed class PipelineDeployOptions
{
    private const string Missing = "pipeline deployment needs --environment-url, --tenant, --client-id and --federated-token-file";

    private readonly Option<string?> _environmentUrl = new("--environment-url") { Description = "Pipeline mode: the URL of the target environment." };
    private readonly Option<string?> _tenant = new("--tenant") { Description = "Pipeline mode: the tenant id of the app registration." };
    private readonly Option<string?> _clientId = new("--client-id") { Description = "Pipeline mode: the client id of the app registration." };
    private readonly Option<string?> _tokenFile = new("--federated-token-file") { Description = "Pipeline mode: the file with the federated (OIDC) token." };
    private readonly Option<bool> _stageAndUpgrade = new("--stage-and-upgrade") { Description = "Pipeline mode: import the managed zip with stage and upgrade." };

    /// <summary>Gets the options of the pipeline mode.</summary>
    public Option[] Options => [_environmentUrl, _tenant, _clientId, _tokenFile, _stageAndUpgrade];

    /// <summary>Gets whether any pipeline option was given.</summary>
    /// <param name="result">The parse result.</param>
    /// <returns><see langword="true"/> for pipeline mode.</returns>
    public bool IsRequested(ParseResult result) => Options.Any(option => result.GetResult(option) is { Implicit: false });

    /// <summary>Gets whether stage and upgrade was asked for.</summary>
    /// <param name="result">The parse result.</param>
    /// <returns>The flag.</returns>
    public bool StageAndUpgrade(ParseResult result) => result.GetValue(_stageAndUpgrade);

    /// <summary>Builds the in-memory profile of the target environment from the options.</summary>
    /// <param name="result">The parse result.</param>
    /// <returns>A production-guarded profile with a federated credential.</returns>
    /// <exception cref="D365Exception">An option is missing or the URL is not absolute HTTPS (<see cref="CliKeys.UsageInvalid"/>).</exception>
    public ConnectionProfile Profile(ParseResult result)
    {
        var values = new[] { _environmentUrl, _tenant, _clientId, _tokenFile }.Select(result.GetValue).ToArray();
        if (values.Any(string.IsNullOrWhiteSpace))
        {
            throw Usage(Missing);
        }

        if (!Uri.TryCreate(values[0], UriKind.Absolute, out var url) || url.Scheme != Uri.UriSchemeHttps)
        {
            throw Usage("--environment-url must be an absolute https URL");
        }

        return new ConnectionProfile
        {
            Name = "pipeline",
            EnvironmentUrl = url,
            EnvironmentType = EnvironmentType.Prod,
            Authentication = new AuthenticationSettings { Kind = AuthenticationKind.FederatedCredential, TenantId = values[1], ClientId = values[2], TokenFilePath = values[3] },
        };
    }

    /// <summary>Creates a usage error.</summary>
    /// <param name="reason">The reason.</param>
    /// <returns>The error.</returns>
    public static D365Exception Usage(string reason) => new(CliKeys.UsageInvalid, new TranslationArgument("reason", reason));
}
