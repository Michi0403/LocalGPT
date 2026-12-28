$ErrorActionPreference='Stop'
Set-StrictMode -Version Latest
# Run with PowerShell on .NET 10 after Build-LocalDevelopment.ps1.
$root=(Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$runtime=dotnet --list-runtimes | Where-Object { $_ -like 'Microsoft.AspNetCore.App 10.0.*' } | Select-Object -Last 1
if ($runtime -notmatch 'Microsoft.AspNetCore.App ([0-9.]+) \[([^\]]+)\]') {throw 'ASP.NET Core 10 is required.'}
$framework=Join-Path $Matches[2] $Matches[1]
foreach ($dll in (Get-ChildItem $framework -File -Filter 'Microsoft*.dll')) {
 if (![AppDomain]::CurrentDomain.GetAssemblies().GetName().Name.Contains($dll.BaseName)){[void][Reflection.Assembly]::LoadFrom($dll.FullName)}
}
$lib=[Reflection.Assembly]::LoadFrom((Resolve-Path (Join-Path $root 'src/LocalGPT/bin/Debug/net10.0/LocalGPT.dll')).Path)
if ([Runtime.InteropServices.RuntimeInformation]::IsOSPlatform([Runtime.InteropServices.OSPlatform]::Linux)) {
 $setup=[Reflection.Assembly]::LoadFrom((Resolve-Path (Join-Path $root 'src/LocalGPTInstallerConsole/bin/Debug/net10.0/LocalGPTInstallerConsole.dll')).Path)
 $expected=if ([string]::IsNullOrWhiteSpace($env:XDG_DATA_HOME)) { Join-Path $env:HOME '.local/share' } else { $env:XDG_DATA_HOME }
 if (![IO.Path]::IsPathFullyQualified($expected)) { throw 'Linux data home must be absolute.' }
 foreach ($assembly in @($lib,$setup)) {
  $type=$assembly.GetType('LocalGPT.LocalGPTUserFolders',$true)
  $actual=$type.GetMethod('ResolveLocalApplicationData',[Reflection.BindingFlags]'Static,NonPublic').Invoke($null,@())
  if ($actual -cne [IO.Path]::GetFullPath($expected)) {throw 'Setup and application must use the active Linux data home.'}
 }
 Write-Output 'Both assemblies resolved the active Linux data home.'
}
function Get-StorageLogger([type]$t) {return [Microsoft.Extensions.Logging.Abstractions.NullLogger[object]].GetGenericTypeDefinition().MakeGenericType($t).GetField('Instance').GetValue($null)}
$serviceType=$lib.GetType('LocalGPT.Services.UserStorageService', $true)
$access=[Microsoft.AspNetCore.Http.HttpContextAccessor]::new()
$access.HttpContext=[Microsoft.AspNetCore.Http.DefaultHttpContext]::new()
$ctx=$access.HttpContext
$ctx.Request.Scheme='http'
$ctx.Request.Host=[Microsoft.AspNetCore.Http.HostString]::new('127.0.0.1',64032)
$ctx.Connection.LocalIpAddress=[Net.IPAddress]::Loopback
$ctx.Connection.RemoteIpAddress=[Net.IPAddress]::Loopback
$token=[Threading.CancellationToken]::None
$logger=Get-StorageLogger $serviceType
$project=Join-Path $root 'src/LocalGPT'
$editors=@('UserStorage.razor','LocalPathExplorer.razor')
foreach ($editor in $editors) {
 $markup=Get-Content -LiteralPath (Join-Path $project "Components/Shared/$editor") -Raw
 $matchesFound=[regex]::Matches($markup,'<DxTextBox\s+@bind-Text="(?:folderName|name)"[^>]*\bBindValueMode="BindValueMode\.OnInput"')
 if ($matchesFound.Count -ne 1) {throw "$editor requires one live folder editor. Found $($matchesFound.Count)."}
}
$qa=Join-Path $root 'artifacts/qa'
foreach ($dir in @((Join-Path $root 'artifacts'),$qa)) {
 if ([IO.Directory]::Exists($dir) -and ([IO.File]::GetAttributes($dir) -band [IO.FileAttributes]::ReparsePoint)) {throw 'Unexpected QA link'}
}
[void][IO.Directory]::CreateDirectory($qa)
$leaf='Storage QA '+[Guid]::NewGuid().ToString('N')
$child=Join-Path $qa $leaf
function Assert-RejectedFolder($svc,$label){
  try { $unexpected=$svc.CreateFolder($qa,$label) }
  catch {
    $why=$_.Exception.GetBaseException()
    if ($why -is [ArgumentException] -or $why -is [UnauthorizedAccessException] -or $why -is [IO.IOException]) {return}
    throw
  }
  throw 'Expected a rejected folder name or operation'
}
$osName=if ([Environment]::OSVersion.Platform -eq [PlatformID]::Win32NT) { 'Windows' } else { 'Unix' }
$os=$lib.GetType("LocalGPT.Services.${osName}PlatformRuntimeService",$true)
$platform=[Activator]::CreateInstance($os,@((Get-StorageLogger $os)))
$service=[Activator]::CreateInstance($serviceType,@($access,$platform,$null,$logger))
try {
 $null=$service.OnConnectionUpAsync($null,$token)
 if(!$service.IsDesktop){throw 'Loopback not enabled'}
 foreach ($bad in '','.', '..', 'a/b','a\b',' spaces ', ('a'+[char]10+'b')) { Assert-RejectedFolder $service $bad }
 if([IO.Directory]::Exists($child)){throw 'QA collision'}
 $created=$service.CreateFolder($qa,$leaf)
 if($created -cne $child -or ![IO.Directory]::Exists($child)){throw 'Creation failed'}
 Assert-RejectedFolder $service $leaf
 $duplicate=Join-Path $qa $leaf.ToLowerInvariant()
 if ([IO.Directory]::Exists($duplicate)) { Assert-RejectedFolder $service ($leaf.ToLowerInvariant()) }
 $windows=$lib.GetType('LocalGPT.Services.WindowsPlatformRuntimeService',$true)
 $platformWindows=[Activator]::CreateInstance($windows,@((Get-StorageLogger $windows)))
 $win=[Activator]::CreateInstance($serviceType,@($access,$platformWindows,$null,$logger))
 $null=$win.OnConnectionUpAsync($null,$token)
 foreach ($bad in 'CON','NUL.txt','COM1','LPT2.md','PRN','name.') { Assert-RejectedFolder $win $bad }
 $null=$service.OnConnectionDownAsync($null,$token)
 if ($service.IsDesktop) { throw 'Gate not reset on disconnect' }
 $ctx.Connection.RemoteIpAddress=[Net.IPAddress]::Parse('192.0.2.1')
 $null=$service.OnConnectionUpAsync($null,$token)
 if ($service.IsDesktop){throw 'Remote access was enabled'}
 Assert-RejectedFolder $service ($leaf+' refused')
 Write-Output 'Local-only inventory gate, single child, duplicate, separators, traversal, whitespace, invalid controls and disconnect passed.'
} finally {
 if((Get-Variable created -ErrorAction SilentlyContinue) -and $created -ceq $child -and [IO.Directory]::Exists($child)){[IO.Directory]::Delete($child,$false)}
}
