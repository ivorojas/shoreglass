# Builds a new version, tags it and publishes it as a GitHub release. Installed copies pick it up within half an hour.
#   powershell -ExecutionPolicy Bypass -File release.ps1 -Version 1.0.1 -Notes "What changed" [-CopyTo "D:\shared folder"]
param([Parameter(Mandatory=$true)][string]$Version, [Parameter(Mandatory=$true)][string]$Notes, [string]$CopyTo, [switch]$NoPublish)
$ErrorActionPreference = "Stop"
$here = $PSScriptRoot; $utf = New-Object Text.UTF8Encoding($false); $repo = "ivorojas/shoreglass"; $account = "ivorojas"
if ($Version -notmatch '^\d+\.\d+\.\d+$') { throw "The version has to look like 1.2.3" }
function Run([scriptblock]$what, [string]$failed) { $e = $ErrorActionPreference; $ErrorActionPreference = "Continue"; & $what 2>&1 | ForEach-Object { "$_" }; $c = $LASTEXITCODE; $ErrorActionPreference = $e; if ($c -ne 0) { throw $failed } }

$f = "$here\src\Numeros.cs"; [IO.File]::WriteAllText($f, [regex]::Replace([IO.File]::ReadAllText($f), '(string Shoreglass = ")[\d.]+(")', "`${1}$Version`${2}"), $utf)
$out = "$here\out"; [void](New-Item -ItemType Directory -Force $out); $exe = "$out\Shoreglass.exe"
Run { cmd /c "`"$here\build.cmd`" `"$exe`"" } "It did not compile"
if ([Diagnostics.FileVersionInfo]::GetVersionInfo($exe).FileVersion -ne "$Version.0") { throw "The program did not get version $Version" }
[IO.File]::WriteAllText("$out\version.txt", "$Version`n$((Get-FileHash $exe -Algorithm SHA256).Hash.ToLower())`n", $utf)

if (-not $NoPublish) {
  $env:GH_TOKEN = (gh auth token --hostname github.com --user $account)
  if (-not $env:GH_TOKEN) { throw "Sign in first: gh auth login" }
  try {
    $git = { git -C $here -c credential.helper= -c "credential.helper=!gh auth git-credential" @args }
    Run { & $git add -A } "git add"
    if (git -C $here status --porcelain) { Run { & $git commit -q -m "Shoreglass $Version" -m $Notes } "git commit" }
    Run { & $git push -q origin main } "git push"
    Run { gh release create "v$Version" $exe "$out\version.txt" -R $repo --latest --title "Shoreglass $Version" --notes $Notes } "The release could not be created"
  } finally { Remove-Item Env:GH_TOKEN -ErrorAction SilentlyContinue }
}
# version.txt goes last: whoever reads the folder never sees half a version.
if ($CopyTo) { Copy-Item $exe "$CopyTo\Shoreglass.exe" -Force; Copy-Item "$out\version.txt" "$CopyTo\version.txt" -Force }
"Shoreglass $Version ready"
