param([string]$RepositoryRoot = (Split-Path -Parent $PSScriptRoot))

$ErrorActionPreference = 'Stop'
$initializationPath = Join-Path $RepositoryRoot 'src/LocalGPT/Services/Persistence/DatabaseInitializationService.cs'
$compatibilityPath = Join-Path $RepositoryRoot 'src/LocalGPT/Services/Persistence/DatabaseMigrationCompatibilityService.cs'
$initialMigrationPath = Join-Path $RepositoryRoot 'src/LocalGPT/Migrations/20260616222639_Initial.cs'
$architecturePath = Join-Path $RepositoryRoot 'docs/architecture/project-data.md'
$chatMemoryPath = Join-Path $RepositoryRoot 'src/LocalGPT/Services/EfChatMemoryService.cs'
$databaseLoggerPath = Join-Path $RepositoryRoot 'src/LocalGPT/Logging/DatabaseLoggerProvider.cs'
$databaseLoggerReadinessPath = Join-Path $RepositoryRoot 'src/LocalGPT/Services/Persistence/DatabaseLoggerReadiness.cs'
$programPath = Join-Path $RepositoryRoot 'src/LocalGPT/Program.cs'

foreach ($path in @($initializationPath, $compatibilityPath, $initialMigrationPath, $architecturePath, $chatMemoryPath, $databaseLoggerPath, $databaseLoggerReadinessPath, $programPath)) {
    if (-not (Test-Path -LiteralPath $path -PathType Leaf)) {
        throw "Required migration-bootstrap file is missing: $path"
    }
}

$hosted = Get-Content -LiteralPath (Join-Path $RepositoryRoot 'src/LocalGPT/Services/Persistence/DatabaseInitializationHostedService.cs') -Raw
$initialization = Get-Content -LiteralPath $initializationPath -Raw
$compatibility = (Get-ChildItem -LiteralPath (Split-Path -Parent $compatibilityPath) -Filter 'DatabaseMigrationCompatibilityService*.cs' -File | Sort-Object Name | ForEach-Object { [IO.File]::ReadAllText($_.FullName) }) -join [Environment]::NewLine
$initial = Get-Content -LiteralPath $initialMigrationPath -Raw
$architecture = Get-Content -LiteralPath $architecturePath -Raw
$chatMemory = Get-Content -LiteralPath $chatMemoryPath -Raw
$databaseLogger = Get-Content -LiteralPath $databaseLoggerPath -Raw
$databaseLoggerReadiness = Get-Content -LiteralPath $databaseLoggerReadinessPath -Raw
$program = Get-Content -LiteralPath $programPath -Raw
$errors = [System.Collections.Generic.List[string]]::new()
if (!$hosted.Contains('IServiceActivityService serviceActivity') -or !$hosted.Contains('serviceActivity.RecordInformation(') -or
    $initialization.Contains('IServiceActivityService')) {
    $errors.Add('Keep activity reporting on the hosted side of database initialization to avoid a logging cycle.')
}

foreach ($token in @(
    'IDatabaseMigrationCompatibilityService migrationCompatibility',
    'await databaseFileHealth.EnsureHealthyOrRecoverAsync',
    'await migrationCompatibility.PrepareAsync',
    'await db.Database.MigrateAsync',
    'await db.Database.GetPendingMigrationsAsync(cancellationToken)',
    'if (pending.Any())',
    'IDatabaseLoggerReadiness databaseLoggerReadiness',
    'databaseLoggerReadiness.MarkReady()')) {
    if (-not ($initialization.IndexOf($token, [StringComparison]::Ordinal) -ge 0)) {
        $errors.Add("Database initialization must retain '$token'.")
    }
}

foreach ($token in @(
    'public sealed partial class DatabaseMigrationCompatibilityService',
    'await ClearAbandonedMigrationLockAsync',
    'abandonedMigrationLockAge = TimeSpan.FromMinutes(10)',
    'sourceConnection.BackupDatabase(destinationConnection)',
    'INSERT OR IGNORE INTO \"__EFMigrationsHistory\"',
    'IsSupportedApplicationLogsBootstrap',
    'SignatureState.Partial',
    'signature.Requirements.Length',
    'did not guess at destructive repairs')) {
    if (-not ($compatibility.IndexOf($token, [StringComparison]::Ordinal) -ge 0)) {
        $errors.Add("Database migration compatibility service must retain '$token'.")
    }
}

if (($compatibility.IndexOf('signature.Requirements.Count`n', [StringComparison]::Ordinal) -ge 0) -or
    $compatibility -match 'signature\.Requirements\.Count\s*(\r?\n|\?|:)') {
    $errors.Add('Migration signature cardinality must use the array Length property, not the Enumerable.Count method group.')
}


foreach ($token in @(
    'IDatabaseLoggerReadiness databaseLoggerReadiness',
    'await databaseLoggerReadiness.WaitUntilReadyAsync(stop.Token).ConfigureAwait(false)',
    'if (!databaseLoggerReadiness.IsReady)',
    'await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false)')) {
    if (-not ($databaseLogger.IndexOf($token, [StringComparison]::Ordinal) -ge 0)) {
        $errors.Add("Database logger startup isolation must retain '$token'.")
    }
}

foreach ($token in @(
    'TaskCompletionSource<bool>',
    'TaskCreationOptions.RunContinuationsAsynchronously',
    'return ready.Task.WaitAsync(cancellationToken)',
    'ready.TrySetResult(true)')) {
    if (-not ($databaseLoggerReadiness.IndexOf($token, [StringComparison]::Ordinal) -ge 0)) {
        $errors.Add("Database logger readiness gate must retain '$token'.")
    }
}

if ($program.IndexOf('AddSingleton<IDatabaseLoggerReadiness, DatabaseLoggerReadiness>()', [StringComparison]::Ordinal) -lt 0) {
    $errors.Add('Program.cs must retain the singleton database logger readiness registration.')
}

$loggerWaitPosition = $databaseLogger.IndexOf('await databaseLoggerReadiness.WaitUntilReadyAsync', [StringComparison]::Ordinal)
$loggerContextPosition = $databaseLogger.IndexOf('await dbContextFactory.CreateDbContextAsync', [StringComparison]::Ordinal)
if (-not ($loggerWaitPosition -ge 0 -and $loggerWaitPosition -lt $loggerContextPosition)) {
    $errors.Add('DatabaseLoggerProvider must wait for database readiness before creating its persistence DbContext.')
}

$finalSeedPosition = $initialization.IndexOf('await RunSeedStageAsync("Council model presets"', [StringComparison]::Ordinal)
$loggerReadyPosition = $initialization.IndexOf('databaseLoggerReadiness.MarkReady()', [StringComparison]::Ordinal)
if (-not ($finalSeedPosition -ge 0 -and $finalSeedPosition -lt $loggerReadyPosition)) {
    $errors.Add('Database logger readiness must open only after the final deterministic seed stage.')
}

$healthPosition = $initialization.IndexOf('await databaseFileHealth.EnsureHealthyOrRecoverAsync', [StringComparison]::Ordinal)
$adoptionPosition = $initialization.IndexOf('await migrationCompatibility.PrepareAsync', [StringComparison]::Ordinal)
$migrationPosition = $initialization.IndexOf('await db.Database.MigrateAsync', [StringComparison]::Ordinal)
if (-not ($healthPosition -ge 0 -and $healthPosition -lt $adoptionPosition -and $adoptionPosition -lt $migrationPosition)) {
    $errors.Add('Database initialization must run health checks, compatibility reconciliation, and EF migration in that order.')
}

foreach ($token in @(
    'CREATE TABLE IF NOT EXISTS "ApplicationLogs"',
    'CREATE INDEX IF NOT EXISTS "IX_ApplicationLogs_LogLevelValue"',
    'CREATE INDEX IF NOT EXISTS "IX_ApplicationLogs_LogLevelValue_TimestampUtc"',
    'CREATE INDEX IF NOT EXISTS "IX_ApplicationLogs_TimestampUtc"')) {
    if (-not ($initial.IndexOf($token, [StringComparison]::Ordinal) -ge 0)) {
        $errors.Add("The initial migration must retain '$token'.")
    }
}

if ($initial -match 'migrationBuilder\.CreateTable\(\s*name:\s*"ApplicationLogs"') {
    $errors.Add('ApplicationLogs must not return to a non-idempotent CreateTable migration operation.')
}

foreach ($token in @(
    'Insert a history row only for a migration whose complete signature is already present',
    'SQLite online backup',
    'Refuse partially applied ambiguous schemas',
    'Clear only a parseable lock older than ten minutes')) {
    if (-not ($architecture.IndexOf($token, [StringComparison]::OrdinalIgnoreCase) -ge 0)) {
        $errors.Add("Database migration architecture documentation must retain '$token'.")
    }
}


foreach ($token in @(
    '20260726133000_AddOrganicSkillsAndHardwareRoutes',
    '20260726150000_AddCouncilTeamScripting',
    'TryRepairKnownMigrationAsync',
    'AddColumnIfMissingAsync',
    'ArchiveMalformedIdentityTableAsync',
    'sourceConnection.BackupDatabase(destinationConnection)')) {
    if (-not ($compatibility.IndexOf($token, [StringComparison]::Ordinal) -ge 0)) {
        $errors.Add("Database compatibility must retain lossless organic/council repair token '$token'.")
    }
}

foreach ($token in @(
    'BeginTransactionAsync',
    '.AsNoTracking()',
    '.ExecuteDeleteAsync(cancellationToken)',
    'ConversationId = conversation.Id',
    'transaction.CommitAsync')) {
    if (-not ($chatMemory.IndexOf($token, [StringComparison]::Ordinal) -ge 0)) {
        $errors.Add("Chat memory snapshot replacement must retain '$token'.")
    }
}
if (($chatMemory.IndexOf('conversation.Messages.Clear()', [StringComparison]::Ordinal) -ge 0)) {
    $errors.Add('Chat memory autosave must not clear a tracked required Messages collection; that causes conceptual-null failures with the required foreign key.')
}

$migrationDirectory = Join-Path $RepositoryRoot 'src/LocalGPT/Migrations'
$migrationFiles = Get-ChildItem -LiteralPath $migrationDirectory -File -Filter '*.cs' |
    Where-Object { $_.Name -notlike '*.Designer.cs' -and $_.Name -ne 'LocalGptMemoryDbContextModelSnapshot.cs' }
# EF migrations carry a context, a stable migration identity and an Up implementation.
# A table signature alone cannot establish that an index or data migration has run.
$legacy = @(
    '20260616222639_Initial'
    '20260711220358_addingGeneralConfigTables'
    '20260725000000_AddProjectCollaboration'
    '20260725030000_AddCodeGenerationChangeReviews'
    '20260725150000_AddChatSessionControl'
    '20260726000000_AddHumanCollaboration'
    '20260726001000_AddDeferredDxAiInvocations'
    '20260726010000_AddDatabaseFirstProjectArchitecture'
    '20260726133000_AddOrganicSkillsAndHardwareRoutes'
    '20260726150000_AddCouncilTeamScripting'
    '20260731152000_AddHumanQuestionFlow'
    '20260802010000_AddCouncilRuntimeClasses'
    '20260802020000_AddEmbeddedFirmwareAndWorkspaceEnvironments'
)
$signatures = @([regex]::Matches($compatibility, 'new\(\s*"(\d{14}_\w+)"\s*,\s*"[^"]+"\s*,\s*\[\s*(Table|Column)\(') | ForEach-Object { $_.Groups[1].Value })
foreach ($id in $legacy) {
    if ($signatures -cnotcontains $id) { $errors.Add("Missing the legacy adoption signature for $id.") }
}
foreach ($id in $signatures) {
    if (@($migrationFiles | Where-Object BaseName -CEQ $id).Count -ne 1) { $errors.Add("No unique EF migration for legacy signature $id.") }
}
foreach ($migrationFile in $migrationFiles) {
    $migrationId = $migrationFile.BaseName
    $body = [IO.File]::ReadAllText($migrationFile.FullName)
    $metadata = $body
    $designer = Join-Path $migrationDirectory ($migrationId + '.Designer.cs')
    if (Test-Path -LiteralPath $designer -PathType Leaf) { $metadata += [IO.File]::ReadAllText($designer) }
    if ($metadata -cnotmatch ('\[Migration\("' + [regex]::Escape($migrationId) + '"\)\]') -or
        $metadata -cnotmatch '\[DbContext\(typeof\(LocalGptMemoryDbContext\)\)\]' -or
        $body -cnotmatch 'override\s+void\s+Up\s*\(MigrationBuilder\b') {
        $errors.Add("Missing or mismatched EF migration signature for $migrationId.")
    }
}
if ($errors.Count -gt 0) {
    $errors | ForEach-Object { Write-Host $_ }
    exit 1
}

Write-Host 'Database migration bootstrap and compatibility-service contracts verified.'
