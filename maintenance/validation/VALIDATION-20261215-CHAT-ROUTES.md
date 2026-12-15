# Chat and goal routing

The [documentation walkthrough](VALIDATION-20261215-DOCS-CASE.md) showed a different provider in the header and in a later planning log. Those records do not establish which selection events occurred. The comparison remains closed. This check made no model requests.

## Reproduction and changes

With a synthetic inventory, the earlier Release assembly resolved a shorter port to a longer one at the front of the list. A missing lock returned the selected fallback. An unavailable Council route with empty participant lists also entered discovery before the streaming notice. The first planning test with a bare name and an explicit Ollama address lost the endpoint. These are separate ways to select an unintended host.

- The composite client requires one exact lock. It rejects a detached session before looking up context or sending a message. The picker retains the transcript when the selected dynamic provider disappears and restores it on return.
- Diagnostic selection uses exact names, normal model aliases and normalized endpoints. A short name stays pinned after resolution. A diagnostic URL can no longer introduce an arbitrary Ollama endpoint or pick the first discovered host. Late discovery may still choose the Council on an unconfigured first visit.
- Streaming preflight runs before discovery. Goal planning and execution stop on an unavailable assignment. A cached preview cannot authorize a different route. The planner preserves a legacy Ollama host with bare model names and checks ambiguity against the entire inventory before filtering unavailable hosts. Discovery and request-supplied routes have distinct diagnostics.

## Verification

A local Release build passed with four existing nullable warnings. It used the cached project references, one CPU and a bounded managed heap. Compiler analyzers, DocFX generation and guest and browser compiler provisioning were off. The source and architecture gates ran.

After building LocalGPT, run `dotnet run -c Release --project tests/ChatProviderRoutes`. All 35 checks passed. They exercised the Chat component’s discovery handler, the composite and Council clients, the public planning and execution entry points, cancellation, cached plans, changing host availability and a partially available team. The fixture stops at the capability probe. It does not evaluate a real provider response.

The 48 in-process Ollama tool and thinking combinations also passed. The independent EF Core 10 query still returned only the current tenant, included the soft-deleted row when requested and restored ordinary filtering on the next query.

## Next case

Before accepting another comparison, persist a reservation for each distinct attempt before provider dispatch. Reopening an unfinished reservation must stop for review. A safety refusal or uncertain delivery ends automatic recovery. Treat an abstention separately. Keep training consent, approval, a held-out family and rollback independent of the demonstration.
