[CmdletBinding()]
param([string]$AssemblyDirectory = (Join-Path $PSScriptRoot '../src/LocalGPT/bin/Debug/net10.0'))
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
# Only exercise the pure projection. No application startup, substitute profile, repository or database.
$root = (Get-Item -LiteralPath $AssemblyDirectory).FullName
$framework = @(Get-ChildItem -LiteralPath (Join-Path $env:DOTNET_ROOT 'shared/Microsoft.AspNetCore.App') -Directory | Where-Object Name -like '10.0.*' | Sort-Object { [version]$_.Name } -Descending)
if ($framework.Count -eq 0) { throw 'Set DOTNET_ROOT to the SDK with ASP.NET Core 10.' }
$null = [Reflection.Assembly]::LoadFrom((Join-Path $framework[0].FullName 'Microsoft.Extensions.Logging.Abstractions.dll'))
$assembly = [Reflection.Assembly]::LoadFrom((Join-Path $root 'LocalGPT.dll'))
$serviceType = $assembly.GetType('LocalGPT.Services.ProjectMaintenanceService', $true)
$constructors = @($serviceType.GetConstructors())
if ($constructors.Count -ne 1) { throw "Expected one maintenance constructor. Found $($constructors.Count)." }
$parameters = @($constructors[0].GetParameters())
$dependencies = [object[]]::new($parameters.Count)
for ($index=0; $index -lt $parameters.Count; $index++) {
    if ($parameters[$index].Name -eq 'logger') {
        $nullLogger = [Microsoft.Extensions.Logging.Abstractions.NullLogger`1].MakeGenericType($serviceType)
        $dependencies[$index] = $nullLogger.GetField('Instance').GetValue($null)
    }
}
$service = $constructors[0].Invoke($dependencies)
$details = [LocalGPT.BusinessObjects.LocalGptProjectDetails]::new()
$project = [LocalGPT.BusinessObjects.LocalGptProject]::new()
$details.Project = $project
$revision = [LocalGPT.BusinessObjects.LocalGptProjectRevision]::new()
$revision.ProjectId = $project.Id
$revision.BranchName = 'untrusted-branch'
$details.Revisions = [LocalGPT.BusinessObjects.LocalGptProjectRevision[]]@($revision)
foreach ($sync in $false,$true) {
    foreach ($publish in $false,$true) {
        $project.PlanRemoteGitSync = $sync
        $project.PlanGitHubReleases = $publish
        foreach ($archived in $false,$true) {
            $project.IsArchived = $archived
            $plan = $service.GetReleasePlan($details,$revision.Id)
            $keys = @($plan.Steps | ForEach-Object Key)
            if (($keys -contains 'hosts') -ne (!$archived)) { throw 'Computer checks must respect the project archive state.' }
            if ($plan.HasReviewedBuild -or ($keys -contains 'sync') -ne ($sync -and !$archived) -or
                ($keys -contains 'github') -ne ($publish -and !$archived) -or
                ($keys -contains 'handoff') -ne ($publish -and !$archived) -or
                $keys -notcontains 'verify' -or ($plan.Steps.Example -join ' ') -match 'untrusted-branch') {
                throw "Incorrect release guidance for sync=$sync, releases=$publish, archived=$archived."
            }
        }
    }
}
$project.IsArchived = $false
$rejected = $false
try { $null = $service.GetReleasePlan($details,[guid]::NewGuid()) }
catch { if ($_.Exception.GetBaseException() -isnot [ArgumentException]) { throw }; $rejected=$true }
if (-not $rejected) { throw 'An unrelated revision was accepted.' }
$revision.CompileVerified=$revision.CouncilVerified=$revision.ReadyForTesting=$true
$evidence = [LocalGPT.BusinessObjects.ProjectBuildVerification]::new()
$evidence.ProjectId=$project.Id
$evidence.RevisionId=$revision.Id
$evidence.BuildSucceeded=$evidence.TestsExecuted=$evidence.TestsSucceeded=$true
$evidence.UserApprovedReadyForTest=$evidence.CouncilReviewSucceeded=$true
$evidence.SourceSnapshotHash=$revision.SourceSnapshotHash='a'*64
$details.BuildVerifications = [LocalGPT.BusinessObjects.ProjectBuildVerification[]]@($evidence)
if (-not $service.GetReleasePlan($details,$revision.Id).HasReviewedBuild) { throw 'Verified, matching evidence was rejected.' }
$evidence.SourceSnapshotHash='b'*64
if ($service.GetReleasePlan($details,$revision.Id).HasReviewedBuild) { throw 'Stale evidence was accepted.' }
Write-Host 'Project planning checks passed for all sync, release and archive states, unrelated revisions and saved build evidence.'
$matchMethod = $serviceType.GetMethod('MatchesPeerCheckout', [Reflection.BindingFlags]'Instance,NonPublic')
$oid = 'b' * 40
$brief = [LocalGPT.BusinessObjects.ComputerBuildBrief]::new('LocalGPT', 'main', $oid, $true)
$clean = "# branch.oid $oid`n# branch.head main`n"
foreach ($text in $clean, $clean.Replace("`n","`r`n"), ($clean + "# branch.upstream origin/main`n# branch.ab +0 -0`n")) {
    if (!$matchMethod.Invoke($service, @($text,$brief))) { throw 'A clean exact checkout was rejected.' }
}
foreach ($text in '', ($clean + '? extra'), ($clean + '1 .M N... file'), ($clean + '# branch.head main'), $clean.Replace('main','(detached)'), $clean.Replace('main','MAIN'), $clean.Replace($oid,('a' * 40))) {
    if ($matchMethod.Invoke($service, @($text,$brief))) { throw 'A mismatched or dirty checkout passed peer verification.' }
}
Write-Host 'Peer checkout parser verified for clean, dirty, detached, duplicate, wrong commit and wrong branch states.'
