// SPDX-License-Identifier: MIT

using D365Tools.Runtime.I18n;

namespace D365Tools.Runtime.Plugins;

/// <summary>
/// Translation keys of the plug-in runtime, in the shape the i18n generator emits. The texts are in
/// <see cref="PluginTextCatalog"/>.
/// </summary>
/// <remarks>
/// TODO: hand-written because the runtime has no i18n resource files yet. Replace with generated keys and catalog
/// once the runtime texts move into resource files that the generator reads.
/// </remarks>
public static class PluginTextKeys
{
    /// <summary>Keys below <c>plugin</c>.</summary>
    public static class Plugin
    {
        /// <summary>An unexpected error occurred. Quote the correlation id {correlationId}.</summary>
        public static readonly TranslationKey Unexpected = new TranslationKey("plugin.unexpected");

        /// <summary>Keys below <c>plugin.expect</c>: the execution context does not match the expectation.</summary>
        public static class Expect
        {
            /// <summary>Registered for {expected}, ran for {actual}.</summary>
            public static readonly TranslationKey Message = new TranslationKey("plugin.expect.message");

            /// <summary>Registered for the steps {expected} (from the registration attributes), ran for {actual}.</summary>
            public static readonly TranslationKey Step = new TranslationKey("plugin.expect.step");

            /// <summary>Expected stage {expected}, ran in {actual}.</summary>
            public static readonly TranslationKey Stage = new TranslationKey("plugin.expect.stage");

            /// <summary>Expected mode {expected}, ran in {actual}.</summary>
            public static readonly TranslationKey Mode = new TranslationKey("plugin.expect.mode");

            /// <summary>Expected table {expected}, ran for {actual}.</summary>
            public static readonly TranslationKey Entity = new TranslationKey("plugin.expect.entity");

            /// <summary>No target was passed.</summary>
            public static readonly TranslationKey Target = new TranslationKey("plugin.expect.target");

            /// <summary>The pre-image {name} is missing.</summary>
            public static readonly TranslationKey PreImage = new TranslationKey("plugin.expect.preImage");

            /// <summary>The post-image {name} is missing.</summary>
            public static readonly TranslationKey PostImage = new TranslationKey("plugin.expect.postImage");

            /// <summary>The depth {actual} exceeds {maximum}.</summary>
            public static readonly TranslationKey Depth = new TranslationKey("plugin.expect.depth");

            /// <summary>The plug-in triggered itself.</summary>
            public static readonly TranslationKey Reentrant = new TranslationKey("plugin.expect.reentrant");

            /// <summary>None of {columns} changed.</summary>
            public static readonly TranslationKey ChangedAny = new TranslationKey("plugin.expect.changedAny");

            /// <summary>Not all of {columns} changed.</summary>
            public static readonly TranslationKey ChangedAll = new TranslationKey("plugin.expect.changedAll");
        }

        /// <summary>Keys below <c>plugin.target</c>.</summary>
        public static class Target
        {
            /// <summary>No target was passed.</summary>
            public static readonly TranslationKey Missing = new TranslationKey("plugin.target.missing");

            /// <summary>The target is a reference, not a row.</summary>
            public static readonly TranslationKey NotRow = new TranslationKey("plugin.target.notRow");

            /// <summary>The target belongs to {actual}, expected {expected}.</summary>
            public static readonly TranslationKey WrongTable = new TranslationKey("plugin.target.wrongTable");
        }

        /// <summary>Keys below <c>plugin.preImage</c>.</summary>
        public static class PreImage
        {
            /// <summary>The pre-image {name} is missing.</summary>
            public static readonly TranslationKey Missing = new TranslationKey("plugin.preImage.missing");
        }

        /// <summary>Keys below <c>plugin.postImage</c>.</summary>
        public static class PostImage
        {
            /// <summary>The post-image {name} is missing.</summary>
            public static readonly TranslationKey Missing = new TranslationKey("plugin.postImage.missing");
        }

        /// <summary>Keys below <c>plugin.image</c>.</summary>
        public static class Image
        {
            /// <summary>The image {name} belongs to {actual}, expected {expected}.</summary>
            public static readonly TranslationKey WrongTable = new TranslationKey("plugin.image.wrongTable");
        }

        /// <summary>Keys below <c>plugin.input</c>.</summary>
        public static class Input
        {
            /// <summary>The input parameter {name} is missing.</summary>
            public static readonly TranslationKey Missing = new TranslationKey("plugin.input.missing");

            /// <summary>The input parameter {name} is {actual}, expected {expected}.</summary>
            public static readonly TranslationKey WrongType = new TranslationKey("plugin.input.wrongType");
        }
    }
}
