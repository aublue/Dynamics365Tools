; Unshipped analyzer release
; https://github.com/dotnet/roslyn-analyzers/blob/main/src/Microsoft.CodeAnalysis.Analyzers/ReleaseTrackingAnalyzers.Help.md

### New Rules

| Rule ID  | Category  | Severity | Notes                                                                 |
| -------- | --------- | -------- | --------------------------------------------------------------------- |
| D365T001 | Dataverse | Error    | EarlyBoundAnalyzer, use early-bound access instead of string literals |
| D365T002 | Dataverse | Error    | PluginContextAnalyzer, use the typed context extensions               |
| D365T003 | Dataverse | Error    | ColumnSetAnalyzer, request explicit columns                           |
| D365T004 | Dataverse | Warning  | ServiceCallInLoopAnalyzer, no organization service calls inside loops |
| D365T005 | Dataverse | Error    | StatelessPluginAnalyzer, plug-ins must be stateless                   |
| D365T006 | Dataverse | Error    | PluginForbiddenApiAnalyzer, API is not allowed in plug-ins            |
