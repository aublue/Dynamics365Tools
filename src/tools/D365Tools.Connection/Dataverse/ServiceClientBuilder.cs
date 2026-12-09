// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Threading.Tasks;
using D365Tools.Connection.Logging;
using D365Tools.Runtime.Errors;
using D365Tools.Runtime.I18n;
using Microsoft.Extensions.Logging;
using Microsoft.PowerPlatform.Dataverse.Client;
using Microsoft.PowerPlatform.Dataverse.Client.Utils;

namespace D365Tools.Connection.Dataverse;

/// <summary>
/// Creates <see cref="ServiceClient"/> instances with external token management. The client logs through a
/// <see cref="RedactingLogger"/>. The constructor connects (it calls the token callback first); a failure is reported as
/// <see cref="ConnectionErrorKeys.DataverseConnectFailed"/>.
/// </summary>
public sealed class ServiceClientBuilder : IServiceClientBuilder
{
    private readonly ILogger _logger;

    /// <summary>Creates the builder.</summary>
    /// <param name="logger">Receives the (redacted) client diagnostics.</param>
    public ServiceClientBuilder(ILogger logger)
    {
        _logger = new RedactingLogger(logger ?? throw new ArgumentNullException(nameof(logger)));
    }

    /// <inheritdoc/>
    public IOrganizationServiceAsync2 Build(Uri environmentUrl, Func<string, Task<string>> tokenCallback)
    {
        ArgumentNullException.ThrowIfNull(environmentUrl);
        try
        {
            return new ServiceClient(environmentUrl, tokenCallback, useUniqueInstance: true, logger: _logger);
        }
        catch (DataverseConnectionException exception)
        {
            throw new D365Exception(
                new D365Error(ConnectionErrorKeys.DataverseConnectFailed, new TranslationArgument("host", environmentUrl.Host)),
                exception);
        }
    }
}
