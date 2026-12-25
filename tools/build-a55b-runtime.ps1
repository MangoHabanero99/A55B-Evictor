# Builds the A-55B runtime (a55b-runtime\src\*.cs) twice, with Unity 2022.3.62f2's Roslyn against the game's assemblies:
#   editor copy  -> Unity\Blueprinter-Editor\Assets\Blueprinter\Mods\A-55B Evictor\Plugins\A55BEvictor.Runtime.dll (no BepInEx;
#                   the prefab's MonoScripts bind to it; replace in place so its .meta GUID stays)
#   game copy    -> outputs\a55b-runtime\A55BEvictor.Runtime.dll (define A55B_RELEASE: also the BepInEx plugin class),
#                   installed in BepInEx\plugins while testing
# Same file name for both: the assembly name, which the bundle's script references use, comes from it.
#   & build-scripts-0.3.3\a55b-runtime\build-a55b-runtime.ps1
$ErrorActionPreference = "Stop"
$root = (Resolve-Path (Join-Path $PSScriptRoot "..\..")).Path
$src = (Get-ChildItem (Join-Path $PSScriptRoot "src\*.cs") | Sort-Object Name).FullName
$build = Join-Path $root "build-scripts-0.3.3\runtime\build-runtime.ps1"
$editorDir = Join-Path $root "Unity\Blueprinter-Editor\Assets\Blueprinter\Mods\A-55B Evictor\Plugins"
$gameDir = Join-Path $root "outputs\a55b-runtime"
New-Item -ItemType Directory -Force $editorDir, $gameDir | Out-Null
$tmp = Join-Path $gameDir "editor"; New-Item -ItemType Directory -Force $tmp | Out-Null
& $build -Source $src -Out (Join-Path $tmp "A55BEvictor.Runtime.dll")
if ($LASTEXITCODE -ne 0) { throw "editor build failed ($LASTEXITCODE)" }
Copy-Item (Join-Path $tmp "A55BEvictor.Runtime.dll") (Join-Path $editorDir "A55BEvictor.Runtime.dll") -Force
$bepinex = Join-Path $root "Unity\Blueprinter-Editor\Assets\Plugins\BepInEx (reference only)\BepInEx.dll"
$unityEngine = "C:\Program Files (x86)\Steam\steamapps\common\Nuclear Option\NuclearOption_Data\Managed\UnityEngine.dll"   # BepInEx's MonoBehaviour base
$gameCode = "C:\Program Files (x86)\Steam\steamapps\common\Nuclear Option\NuclearOption_Data\Managed\Assembly-CSharp.dll"   # the game itself: A55BControlsFilter.cs (never shipped)
# local-only.txt (one source file name per line, # comments): features kept out of the game copy (pilot, 2026-12-17: "remove the
# napalm from the build"). The editor copy keeps them, so the builder can still build their stashed assets; the game copy is
# checked to hold none of their types.
$localOnlyFile = Join-Path $PSScriptRoot "local-only.txt"
$localOnly = @(); if (Test-Path $localOnlyFile) { $localOnly = @(Get-Content $localOnlyFile | % { ($_ -replace '#.*$', '').Trim() } | ? { $_ }) }
foreach ($n in $localOnly) { if (-not ($src | ? { (Split-Path $_ -Leaf) -eq $n })) { throw "local-only.txt names $n, which is not in src" } }
$gameSrc = @($src | ? { $localOnly -notcontains (Split-Path $_ -Leaf) })
$localTypes = @(foreach ($n in $localOnly) { Select-String -Path (Join-Path $PSScriptRoot "src\$n") -Pattern '^\s*(?:public |internal )?(?:sealed |static |abstract )*class (\w+)' | % { $_.Matches[0].Groups[1].Value } })
# Release version (2026-12-18): A55BBuilder.Version goes into the game copy's assembly, file and plugin versions (generated
# ReleaseInfo, as the SB-3's build-release.ps1 does), and CREDITS.txt rides in it as resource CREDITS.txt. The editor copy stays
# without either: the prefab's MonoScripts bind to the assembly by name only.
$builderSrc = Join-Path $root "Unity\Blueprinter-Editor\Assets\Editor\A55B\A55BBuilder.cs"
$version = ([regex]::Match((Get-Content $builderSrc -Raw), 'const string Version = "([^"]+)"')).Groups[1].Value
if ($version -notmatch '^\d+\.\d+\.\d+$') { throw "Could not read A55BBuilder.Version (got '$version')." }
$info = Join-Path $tmp "ReleaseInfo.g.cs"
Set-Content $info -Encoding ascii -Value ("[assembly: System.Reflection.AssemblyVersion(`"$version.0`")] " +
  "[assembly: System.Reflection.AssemblyFileVersion(`"$version.0`")] [assembly: System.Reflection.AssemblyInformationalVersion(`"$version`")] " +
  "namespace A55BEvictor { static class ReleaseInfo { public const string Version = `"$version`"; } }")
$credits = Join-Path $PSScriptRoot "CREDITS.txt"
if (-not (Test-Path $credits)) { throw "CREDITS.txt missing" }
& $build -Source ($gameSrc + $info) -Out (Join-Path $gameDir "A55BEvictor.Runtime.dll") -Define A55B_RELEASE -Reference $bepinex, $unityEngine, $gameCode -Resource "$credits,CREDITS.txt"
if ($LASTEXITCODE -ne 0) { throw "game build failed ($LASTEXITCODE)" }
if ($localOnly.Count) {
  $names = [System.Text.Encoding]::UTF8.GetString([IO.File]::ReadAllBytes((Join-Path $gameDir "A55BEvictor.Runtime.dll")))
  foreach ($t in $localTypes) { if ($names -match "\b$t\b") { throw "game copy still holds local-only type $t" } }
  "game copy without local-only $($localOnly -join ', ') (types $($localTypes -join ', ') absent)" }
$gv = [Diagnostics.FileVersionInfo]::GetVersionInfo((Join-Path $gameDir "A55BEvictor.Runtime.dll"))
if ($gv.FileVersion -ne "$version.0") { throw "game copy file version $($gv.FileVersion), expected $version.0" }
"game copy version $($gv.ProductVersion) (A55BBuilder.Version), CREDITS.txt embedded"
foreach ($f in (Join-Path $editorDir "A55BEvictor.Runtime.dll"), (Join-Path $gameDir "A55BEvictor.Runtime.dll")) {
  "$f, $((Get-Item $f).Length) bytes, SHA-256 $((Get-FileHash $f).Hash)" }
