# A-55B single-DLL release (2026-12-18, pilot: "prep the A-55B github; we want it to be NOMM compliant like the SB-3 ... this is our
# v0.1.0"). The SB-3's build-release.ps1 for the A-55B. Run after the Unity build (A55BBuilder.BuildPackageCheck):
#   & build-scripts-0.3.3\a55b-runtime\build-a55b-release.ps1
# Compiles every runtime source but local-only.txt's, plus A55BPlugin.cs (define A55B_RELEASE) and a generated ReleaseInfo, into
# one A55BEvictor.Runtime.dll with the built A55BEvictor_<version>.nobp and CREDITS.txt embedded as manifest resources (Blueprinter
# takes every resource ending in .nobp from each plugin assembly), checks it, and writes
#   Unity\build\A-55B Evictor\release\A-55B_Evictor_<version>.dll   the one file to give out (BepInEx\plugins\...), and CREDITS.txt
# The assembly name must stay A55BEvictor.Runtime: the package's MonoScripts bind to it by name.
# The test install (install-a55b-test.ps1: the game copy without the package, plus the package as a Blueprinter addon) is left as
# it is; never install both, or the aircraft loads twice.
param([string]$Build = (Join-Path $PSScriptRoot "..\..\Unity\build\A-55B Evictor"))
$ErrorActionPreference = "Stop"
$Build = (Resolve-Path $Build).Path
$root = (Resolve-Path (Join-Path $PSScriptRoot "..\..")).Path
$builder = Join-Path $root "Unity\Blueprinter-Editor\Assets\Editor\A55B\A55BBuilder.cs"
$version = ([regex]::Match((Get-Content $builder -Raw), 'const string Version = "([^"]+)"')).Groups[1].Value
if ($version -notmatch '^\d+\.\d+\.\d+$') { throw "Could not read A55BBuilder.Version (got '$version')." }
$pkg = Get-Item (Join-Path $Build "A55BEvictor_$version.nobp") -ErrorAction Stop
$bepinex = Join-Path $root "Unity\Blueprinter-Editor\Assets\Plugins\BepInEx (reference only)\BepInEx.dll"
$unityEngine = "C:\Program Files (x86)\Steam\steamapps\common\Nuclear Option\NuclearOption_Data\Managed\UnityEngine.dll"
$harmony = "C:\Program Files (x86)\Steam\steamapps\common\Nuclear Option\BepInEx\core\0Harmony.dll"   # HarmonyX, part of BepInEx: A55BTfrPatch.cs (never shipped)
$editorDll = Join-Path $root "Unity\Blueprinter-Editor\Assets\Blueprinter\Mods\A-55B Evictor\Plugins\A55BEvictor.Runtime.dll"
$credits = Join-Path $PSScriptRoot "CREDITS.txt"
if (-not (Test-Path $credits)) { throw "$credits not found." }

$tmp = Join-Path ([IO.Path]::GetTempPath()) "a55b-release"
if (Test-Path $tmp) { Remove-Item -Recurse -Force $tmp }
New-Item -ItemType Directory $tmp | Out-Null
$info = Join-Path $tmp "ReleaseInfo.g.cs"
# the assembly version carries the release version (NOMNOM: the listed version must match the DLL's metadata)
Set-Content $info -Encoding ascii -Value ("[assembly: System.Reflection.AssemblyVersion(`"$version.0`")] " +
  "[assembly: System.Reflection.AssemblyFileVersion(`"$version.0`")] [assembly: System.Reflection.AssemblyInformationalVersion(`"$version`")] " +
  "namespace A55BEvictor { static class ReleaseInfo { public const string Version = `"$version`"; public const string Package = `"$($pkg.Name)`"; } }")
$localList = Join-Path $PSScriptRoot "local-only.txt"
$localOnly = @(if (Test-Path $localList) { Get-Content $localList | ForEach-Object { ($_ -replace '#.*$', '').Trim() } | Where-Object { $_ } })
foreach ($n in $localOnly) { if (-not (Test-Path (Join-Path $PSScriptRoot "src\$n"))) { throw "local-only.txt names $n, which is not in src." } }
$localTypes = @($localOnly | ForEach-Object { [regex]::Matches((Get-Content (Join-Path $PSScriptRoot "src\$_") -Raw), '\b(?:class|struct|enum|interface)\s+(\w+)') | ForEach-Object { $_.Groups[1].Value } })
"left out of the release (local only): $(if ($localOnly) { $localOnly -join ', ' } else { 'nothing' })"
$sources = @((Get-ChildItem (Join-Path $PSScriptRoot "src\*.cs") | Sort-Object Name | Where-Object { $localOnly -notcontains $_.Name }).FullName) + $info
$out = Join-Path $tmp "A55BEvictor.Runtime.dll"
& (Join-Path $root "build-scripts-0.3.3\runtime\build-runtime.ps1") -Source $sources -Out $out -Define "A55B_RELEASE" `
  -Reference $bepinex, $unityEngine, $harmony -Resource "$($pkg.FullName),$($pkg.Name)", "$credits,CREDITS.txt"
if ($LASTEXITCODE -ne 0) { throw "Release compile failed ($LASTEXITCODE)." }

# checks in a child process, so no assembly stays loaded and the file is not locked
$check = @'
param($dll, $pkgPath, $pkgName, $bepinex, $version, $creditsPath, $localTypes)
$ErrorActionPreference = "Stop"
$m = "C:\Program Files (x86)\Steam\steamapps\common\Nuclear Option\NuclearOption_Data\Managed"
foreach ($d in Get-ChildItem $m -Filter *.dll) { try { if ($d.Name -notmatch '^(mscorlib|System|netstandard)') { $null = [Reflection.Assembly]::LoadFrom($d.FullName) } } catch {} }
$null = [Reflection.Assembly]::LoadFrom($bepinex)
$null = [Reflection.Assembly]::LoadFrom('C:\Program Files (x86)\Steam\steamapps\common\Nuclear Option\BepInEx\core\0Harmony.dll')
$a = [Reflection.Assembly]::Load([IO.File]::ReadAllBytes($dll))
$fail = @()
if ($a.GetName().Name -ne "A55BEvictor.Runtime") { $fail += "assembly name is $($a.GetName().Name)" }
"assembly version: " + $a.GetName().Version
if ($a.GetName().Version.ToString() -ne "$version.0") { $fail += "assembly version is $($a.GetName().Version), not $version.0" }
$res = @($a.GetManifestResourceNames())
"resources: " + ($res -join ", ")
if ($res.Count -ne 2 -or $res -notcontains $pkgName -or $res -notcontains "CREDITS.txt") { $fail += "expected exactly the resources $pkgName and CREDITS.txt" }
$cs = $a.GetManifestResourceStream("CREDITS.txt")
if ($cs) {
  $ms = New-Object IO.MemoryStream; $cs.CopyTo($ms); $cs.Close()
  if ([Convert]::ToBase64String($ms.ToArray()) -ne [Convert]::ToBase64String([IO.File]::ReadAllBytes($creditsPath))) { $fail += "embedded CREDITS.txt differs from the file" }
  else { "embedded CREDITS.txt: $($ms.Length) bytes, matches the file" }
}
$s = $a.GetManifestResourceStream($pkgName)
$sha = [Security.Cryptography.SHA256]::Create()
$h1 = [BitConverter]::ToString($sha.ComputeHash($s)) -replace '-'; $s.Close()
$h2 = (Get-FileHash $pkgPath -Algorithm SHA256).Hash
"embedded package SHA-256 $h1, file $h2"
if ($h1 -ne $h2) { $fail += "embedded package differs from the file" }
$types = @(); try { $types = $a.GetTypes() } catch [Reflection.ReflectionTypeLoadException] { $types = $_.Exception.Types | Where-Object { $_ } }
foreach ($t in "A55BEvictor.Plugin", "A55BEvictor.A55BScreens", "A55BEvictor.A55BSweepLimit", "A55BEvictor.A55BCompat") { if (-not ($types | Where-Object { $_.FullName -eq $t })) { $fail += "missing type $t" } }
$names = @($types | ForEach-Object { $_.Name })
foreach ($t in ($localTypes -split ',' | Where-Object { $_ })) { if ($names -contains $t) { $fail += "local-only type $t is in the release" } }
foreach ($t in $names) { if ($t -match 'Probe|Diag|Telemetry.*Probe|Napalm') { $fail += "test or retired type $t is in the release" } }
$p = $types | Where-Object { $_.FullName -eq "A55BEvictor.Plugin" }
if ($p) {
  "plugin base: " + $p.BaseType.FullName
  foreach ($c in $p.CustomAttributes) { "plugin attribute: " + $c.ToString() }
  $bp = $p.CustomAttributes | Where-Object { $_.AttributeType.Name -eq "BepInPlugin" }
  if (-not $bp -or $bp.ConstructorArguments[2].Value -ne $version) { $fail += "BepInPlugin version is not $version" }
}
"references: " + (($a.GetReferencedAssemblies() | ForEach-Object { $_.Name }) -join ", ")
if ($fail) { "FAIL: " + ($fail -join "; "); exit 1 } else { "release checks OK" }
'@
$checkPs = Join-Path $tmp "check.ps1"; Set-Content $checkPs $check -Encoding ascii
powershell -NoProfile -File $checkPs $out $pkg.FullName $pkg.Name $bepinex $version $credits ($localTypes -join ',')
if ($LASTEXITCODE -ne 0) { throw "Release checks failed." }
"--- compared with the editor copy ($editorDll):"
powershell -NoProfile -File (Join-Path $root "build-scripts-0.3.3\il-tools\compare-runtime-dll.ps1") -OldDll $editorDll -NewDll $out | Select-String -Pattern '^serialized fields|^members in' | ForEach-Object { $_.Line }

$rel = Join-Path $Build "release"; New-Item -ItemType Directory -Force $rel | Out-Null
Get-ChildItem $rel -File | ForEach-Object { Remove-Item -Force $_.FullName }
$final = Join-Path $rel "A-55B_Evictor_$version.dll"
Copy-Item $out $final
Copy-Item -Force $credits (Join-Path $rel "CREDITS.txt")
$f = Get-Item $final
"release: $($f.FullName), $($f.Length) bytes, SHA-256 $((Get-FileHash $f.FullName).Hash)"
Remove-Item -Recurse -Force $tmp
