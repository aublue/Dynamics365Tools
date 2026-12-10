<!-- SPDX-License-Identifier: MIT -->

# D365Tools.Runtime.Errors

Key-based end-user errors for Dataverse projects. License: MIT. Target frameworks: `net462` and `net11.0`.

- `D365Error` and `D365Exception` carry an i18n key and structured arguments instead of a message text.
- `ErrorMessageFormatter` renders the translated text in the `text (code)` format that users see.
- `Guard` holds the argument checks that `net462` lacks.

Signed `net462` plug-ins do not reference this package: `D365Tools.Runtime.Plugins` compiles these sources into the
plug-in assembly. Tools, tests and `net11.0` code reference it as a normal package (see docs/adr/0037 and 0051).
