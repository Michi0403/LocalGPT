# Projects, workspaces, and persistence

## Database-first project model

LocalGPT stores the project model in SQLite through EF Core. The database describes the user's technical intent independently of a particular checkout path or language.

Core records include projects, versions, revisions, requirements, requirement links, artifacts, topics, knowledge links, tracked files, workspace roots, compiler installations, build verifications, and Council review records.

## Identity and paths

Stable identifiers belong to database records. Paths are mutable location data. A project can have several workspace roots or move to another machine without changing its conceptual identity.

Tracked files use normalized relative paths and hashes. This supports exact-source review and prevents a report about one file version from being mistaken for evidence about another.

## Workspace service boundary

The workspace resolver maps a project/revision to an approved root and validates:

- path containment;
- expected structure;
- read/write requirements;
- file-pattern policy;
- environment variables;
- compiler/tool availability;
- danger findings.

The project service does not execute compilers. The artifact service does not silently replace tracked files. The command runner does not decide project policy.

## Compiler inventory

Compiler installations are explicit records with path, version, supported workload, and validation state. Discovery can propose installations; the user selects what the project may use.

Build verification stores the command plan, revision, timing, exit status, bounded output, and artifact evidence. A successful historical record is not a standing approval for future execution.

## EF Core initialization

Database initialization supports both clean installs and older development databases that may contain application tables before migration history was complete.

The bootstrap sequence must:

1. open the configured database safely;
2. inspect migration history and existing schema;
3. distinguish an empty database from a legacy schema;
4. apply or baseline migrations in the maintained order;
5. preserve user data;
6. initialize seed/catalog data idempotently;
7. expose readiness to dependent services.

Logging tables are handled carefully so diagnostic logging does not recurse into an unready database.

## Migration snapshots

EF migration snapshots and generated migrations are architecture artifacts. They must remain ordered, compilable, and consistent with the context model. Manual fixes should not create duplicate identities or silently drop columns.

## Knowledge and runtime policy

Seed services initialize known catalogs and policy definitions. Mutable values are stored in the database or owning service, not in global static collections. User changes remain distinct from shipped defaults.

User-observable behavior policy is configuration data. BusinessObjects define its serializable contract; Services and Controllers validate, persist, reset, and expose it through dependency injection. Shipped social-team presets, prompts, capability/function policies, retry counts, and recovery behavior are resettable templates only and must never become a hidden second runtime policy in orchestration code. Technical implementation invariants such as protocol compatibility identifiers, serialization names, framework wiring, and bounded in-memory buffer mechanics remain code-owned because editing them would change implementation safety or compatibility rather than user behavior. System/model prompt prose follows the same rule: operational methods must not invent system prompts, model instructions, Council briefings, or other AI-behavior policy. Those values resolve through injected prompt/runtime-policy owners whose resettable defaults are database-seeded. Regex pattern strings likewise belong to the database-backed regex catalog and are consumed through the regex services. Ordinary localized UI copy, operational status text, diagnostic logger templates, technical identifiers, URLs, markup, and CSS classes remain owned by their existing localization/text-service or implementation boundaries instead of being misclassified as model policy. `Assert-RuntimeTextOwnership.ps1` is intentionally baseline-free for model-prompt and regex ownership so current violations are reported rather than grandfathered.

## Durable entity contract

The database-first model keeps the important records explicit:

- `LocalGptProject` owns revisions, requirements, artifacts, topics, and versions.
- `LocalGptProjectRevision` stores ancestry, status, structure metadata, and build evidence without touching Git or files by itself.
- `LocalGptProjectRequirementLink` maps a requirement to a stable function, service, controller, business object, table, configuration, variable, regex, prompt, knowledge entry, or generated-code target.
- `ProjectDocumentImport` stores bounded normalized text with source, hash, and safety metadata.

Before a Council step calls a function, it identifies the project/revision, maps the task to approved requirements, states missing evidence, and chooses the smallest relevant function set. **Function availability is not a reason to call it.**

## Migration compatibility sequence

Older owner databases can contain application tables before EF migration history was complete. Compatibility handling therefore performs SQLite health checks, schema inspection, stale-lock handling, and a **SQLite online backup** before adopting history or migrating a compatible logging table. Insert a history row only for a migration whose complete signature is already present. Clear only a parseable lock older than ten minutes. The compatibility service can adopt only explicitly described legacy schema changes. EF owns all other migrations, including data updates and index changes. The initializer checks for pending migrations after EF returns and before column retirement or seeding. **Refuse partially applied ambiguous schemas** and report the missing markers plus the backup path instead of guessing.

### Dropping columns on SQLite

The EF SQLite migration generator cannot drop or alter columns, keys or constraints. It throws `NotSupportedException` for `DropColumnOperation` and stops startup. A migration's `Up` therefore never calls `DropColumn`, `AlterColumn` or the key and constraint operations; `build/Assert-EfModelSnapshotConsistency.ps1` fails the build when one does.

When a migration replaces a column:

1. `Up` adds the replacement columns and maps the data, and leaves the old column in place.
2. A `SqliteColumnRetirement` entry in `DatabaseMigrationCompatibilityService.ColumnRetirement.cs` names the old column, the migration, the replacement columns and an idempotent backfill.
3. Right after migration and before any seed stage, `ReconcileAfterMigrationAsync` checks the real database:
   - the old column still exists;
   - the migration is recorded in `__EFMigrationsHistory`;
   - the replacement columns exist;
   - no index, primary key, foreign key, trigger or view uses the old column;
   - the linked SQLite supports `ALTER TABLE … DROP COLUMN` (3.35 or newer).
4. If every check passes, it takes the compatibility backup and then, in one transaction, runs the backfill, drops the column and verifies the result (column gone, no foreign-key violations).
5. If a check fails, the column is kept and the reason is logged. When the kept column is `NOT NULL` without a default, it would reject every insert, so startup stops with the reason instead of failing later in a seed stage.

The step is idempotent and runs on every start, so an interrupted drop finishes on the next start.

The database logger uses a separate readiness gate so queued startup diagnostics cannot write through EF while migrations and deterministic seed stages are still running.

## Snapshot ordering contract

`LocalGptMemoryDbContextModelSnapshot` is executable model-building code. Keep **properties first**, configure **relationships** only after both entity property blocks exist, and add collection navigations after the matching relationships. An early navigation-only call can accidentally create a shared `Dictionary<string, object>` entity under the CLR type name.

Run `build/Assert-EfSnapshotArchitecture.ps1` after editing the context, an EF entity, a migration, or the snapshot. Static ordering checks protect against the known regression; they do not replace a real migration smoke test.

## Data safety

Database rows, imported JSON, and localization catalogs are untrusted inputs. Services validate shape and bounds before using them to construct paths, commands, routes, or UI markup.

## Game projects: authoring above, runtime below

A project whose persisted `ProjectType` is `Game` is a first-class LocalGPT game-authoring workspace. The Project system owns the editable metadata, revisions, requirements, workspace files, project artifacts, and the explicit build step. The game runtime does **not** own those authoring concerns.

```mermaid
flowchart TD
    P[LocalGPT Project system] --> GP[Game project authoring]
    GP --> R[Revisions / requirements / files / artifacts]
    R --> B[GameProjectService build]
    B --> D[ProjectGameDefinition artifact]
    D --> G[GameDirector / CouncilGameSessionService]
    G --> I[Shared input contract]
    G --> O[Runtime state and events]
    G --> A[ASCII renderer]
    I --> H[Human / keyboard]
    I --> OP[ASCII Operator]
    I --> AI[AI player / Council role / director]
```

The editable runtime-facing settings are persisted in a one-to-one `LocalGptGameProjectProfile` owned by `LocalGptProject`. Migration `20260916204500_AddGameProjectAuthoringProfiles` creates that table and the model snapshot keeps the relationship explicit. Requirements remain normal `LocalGptProjectRequirement` rows instead of being flattened into the profile. Saving the game design updates the profile; building is a separate approval-gated operation.

The build output is stored as an approved `GameBuild` project artifact named `Runtime Definition` with media type `application/vnd.localgpt.game+json`. That artifact captures the owning project/version, source authoring-profile id, current revision id, the ids of user-approved requirements visible to the build, selected runtime profile, display identity, Council team, control/director defaults, terminal dimensions, map seed, and scenario. GameDirector receives that compiled definition when a game is launched; it does not query or mutate project-authoring state. This makes the build traceable back to the exact Project-system design baseline without adding Project ownership to the runtime.

Game-project work is also represented by maintained Council presets rather than one generic development team. `game-project-discovery` collects and confirms user requirements before persisting them; `game-project-development` turns approved requirements and the saved profile into a build; `game-engine-extension-development` handles genuinely reusable lower-layer engine capabilities and explicitly reviews migrations/architecture guards; `game-project-playtest` evaluates a built artifact against its durable requirement baseline. Seed evolution preserves user-modified team configurations.

The existing corridor and Green Dragon sessions remain compatible built-in entry points. Project games use the same lower runtime through the `Corridor` or `Story` runtime profile, so game identity is no longer required to be one of the two historical runtime keys when the session comes from an approved project build. This is intentionally additive: future runtime profiles can expand what Game projects build without moving project ownership into the runtime.
