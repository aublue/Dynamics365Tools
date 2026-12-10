<!-- SPDX-License-Identifier: MIT -->

# D365Tools.Runtime.I18n

Translation runtime for Dataverse projects. License: MIT. Target frameworks: `net462` and `net11.0`.

- `TranslationKey`, `ITranslationCatalog` and `InMemoryTranslationCatalog` hold the texts per key and language.
- `Translator` resolves a key along the language chain (user language, then fallback) and formats placeholders.
- Generated key and catalog classes (`dvt gen`) build on these types.

Signed `net462` plug-ins do not reference this package: `D365Tools.Runtime.Plugins` compiles these sources into the
plug-in assembly. Tools, tests and `net11.0` code reference it as a normal package (see docs/adr/0037 and 0051).
