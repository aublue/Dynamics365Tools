; Unshipped analyzer release
; https://github.com/dotnet/roslyn-analyzers/blob/main/src/Microsoft.CodeAnalysis.Analyzers/ReleaseTrackingAnalyzers.Help.md

### New Rules

Rule ID | Category | Severity | Notes
--------|----------|----------|-------
D365T001 | Dataverse | Error | EarlyBoundAnalyzer, use early-bound access instead of string literals
D365T002 | Dataverse | Error | PluginContextAnalyzer, use the typed context extensions
D365T003 | Dataverse | Error | ColumnSetAnalyzer, request explicit columns
D365T004 | Dataverse | Warning | ServiceCallInLoopAnalyzer, no organization service calls inside loops
D365T005 | Dataverse | Error | StatelessPluginAnalyzer, plug-ins must be stateless
D365T006 | Dataverse | Error | PluginForbiddenApiAnalyzer, API is not allowed in plug-ins
D365T007 | Dataverse | Error | AsyncStepStageAnalyzer, asynchronous steps run in PostOperation only
D365T008 | Dataverse | Error | FilteringAttributesAnalyzer, filtering attributes apply to Update steps only
D365T009 | Dataverse | Error | ImageAvailabilityAnalyzer, entity image is not available for the step
D365T010 | Dataverse | Error | StepTableAnalyzer, step needs a table
D365T011 | Dataverse | Error | DuplicateStepAnalyzer, step is declared twice
D365T012 | Dataverse | Error | StepOptionsAnalyzer, step options are inconsistent
D365T013 | Dataverse | Error | ImageDeclarationAnalyzer, image declaration is invalid
D365T014 | Dataverse | Error | RegistrationTargetAnalyzer, registration attributes belong on plug-in classes
D365T015 | Dataverse | Error | PartialPluginAnalyzer, plug-in classes with registration attributes must be partial
