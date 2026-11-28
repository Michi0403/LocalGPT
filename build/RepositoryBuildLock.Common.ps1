function Enter-LocalGptRepositoryBuildLock {
    param(
        [Parameter(Mandatory)][string]$RepositoryRoot,
        [Parameter(Mandatory)][string]$Operation
    )

    $artifactsDirectory = Join-Path $RepositoryRoot 'artifacts'
    [void][IO.Directory]::CreateDirectory($artifactsDirectory)
    $lockPath = Join-Path $artifactsDirectory '.localgpt-build.lock'
    try {
        # Keep the file in place so concurrent callers always open the same lock.
        return [IO.File]::Open($lockPath, [IO.FileMode]::OpenOrCreate, [IO.FileAccess]::ReadWrite, [IO.FileShare]::None)
    }
    catch [IO.IOException] {
        throw [IO.IOException]::new("LocalGPT cannot start $Operation because it could not acquire the checkout build lock at '$lockPath'. If a PowerShell build or cleanup is running in this checkout, wait for it to finish and retry.", $_.Exception)
    }
}
