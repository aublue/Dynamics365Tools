// SPDX-License-Identifier: AGPL-3.0-only

namespace D365Tools.Alm.Dataverse;

/// <summary>
/// Logical names of the platform tables and columns the ALM commands use. These system tables are not part of a
/// project's generated early-bound model, so this class is the one place that names them (see ADR 0046).
/// </summary>
internal static class SystemTables
{
    public static class AsyncOperation
    {
        public const string Table = "asyncoperation";
        public const string StatusCode = "statuscode";
        public const string Message = "message";
        public const string FriendlyMessage = "friendlymessage";
    }

    public static class VariableDefinition
    {
        public const string Table = "environmentvariabledefinition";
        public const string Id = "environmentvariabledefinitionid";
        public const string SchemaName = "schemaname";
    }

    public static class VariableValue
    {
        public const string Table = "environmentvariablevalue";
        public const string Definition = "environmentvariabledefinitionid";
        public const string SchemaName = "schemaname";
        public const string Value = "value";
    }

    public static class WebResource
    {
        public const string Table = "webresource";
        public const string Name = "name";
        public const string Content = "content";
    }

    public static class PluginAssembly
    {
        public const string Table = "pluginassembly";
        public const string Id = "pluginassemblyid";
        public const string Name = "name";
        public const string Version = "version";
        public const string Culture = "culture";
        public const string PublicKeyToken = "publickeytoken";
        public const string Content = "content";
        public const string SourceType = "sourcetype";
        public const string IsolationMode = "isolationmode";
    }

    public static class PluginType
    {
        public const string Table = "plugintype";
        public const string Id = "plugintypeid";
        public const string Assembly = "pluginassemblyid";
        public const string TypeName = "typename";
        public const string Name = "name";
        public const string FriendlyName = "friendlyname";
    }

    public static class Step
    {
        public const string Table = "sdkmessageprocessingstep";
        public const string Id = "sdkmessageprocessingstepid";
        public const string Name = "name";
        public const string Description = "description";
        public const string Stage = "stage";
        public const string Mode = "mode";
        public const string Rank = "rank";
        public const string FilteringAttributes = "filteringattributes";
        public const string AsyncAutoDelete = "asyncautodelete";
        public const string PluginType = "plugintypeid";
        public const string EventHandler = "eventhandler";
        public const string Message = "sdkmessageid";
        public const string Filter = "sdkmessagefilterid";
        public const string SupportedDeployment = "supporteddeployment";
    }

    public static class StepImage
    {
        public const string Table = "sdkmessageprocessingstepimage";
        public const string Step = "sdkmessageprocessingstepid";
        public const string Name = "name";
        public const string EntityAlias = "entityalias";
        public const string ImageType = "imagetype";
        public const string MessagePropertyName = "messagepropertyname";
        public const string Attributes = "attributes";
    }

    public static class Message
    {
        public const string Table = "sdkmessage";
        public const string Id = "sdkmessageid";
        public const string Name = "name";
    }

    public static class MessageFilter
    {
        public const string Table = "sdkmessagefilter";
        public const string Id = "sdkmessagefilterid";
        public const string Message = "sdkmessageid";
        public const string PrimaryTable = "primaryobjecttypecode";
    }
}
