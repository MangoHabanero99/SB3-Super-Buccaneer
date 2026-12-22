# Single-DLL release (0.11.34, pilot's request). Run after the Unity build (Apply + BundleCheck):
#   & build-scripts-0.3.3\runtime\build-release.ps1
# Compiles every runtime source plus SuperBuccaneerPlugin.cs (define SUPER_BUCCANEER_RELEASE) into one
# SuperBuccaneer.Runtime.dll with the built .nobp embedded as a manifest resource, checks it, and lays out Unity\build:
#   Unity\build\Super Buccaneer S.1A\SuperBuccaneer.Runtime.dll   the only file to give out (BepInEx\plugins\...)
#   Unity\build\SuperBuccaneerS1A_<version>.nobp                 the same package, loose, for checks and baselines
# The assembly name must stay SuperBuccaneer.Runtime: the package's MonoScripts (Systems, LaserPod) bind to it by name.
# The Unity editor keeps its own BepInEx-free copy (Plugins/SuperBuccaneer.Runtime.dll); do not replace it with this one.
param([string]$Build = (Join-Path $PSScriptRoot "..\..\Unity\build"))
$ErrorActionPreference = "Stop"
$Build = (Resolve-Path $Build).Path
$root = (Resolve-Path (Join-Path $PSScriptRoot "..\..")).Path
$folder = Join-Path $Build "Super Buccaneer S.1A"
# The version is SuperBuccaneerBuilder.Version; its package must be in the plugin folder (fresh from the Unity build).
$builder = Join-Path $root "Unity\Blueprinter-Editor\Assets\Editor\SuperBuccaneer\SuperBuccaneerBuilder.cs"
$version = ([regex]::Match((Get-Content $builder -Raw), 'const string Version = "([^"]+)"')).Groups[1].Value
if (-not $version) { throw "Could not read SuperBuccaneerBuilder.Version." }
$pkgPath = Join-Path $folder "SuperBuccaneerS1A_$version.nobp"
if (-not (Test-Path $pkgPath)) { throw "$pkgPath not found. Run the Unity build first." }
$pkg = Get-Item $pkgPath
$bepinex = Join-Path $root "Unity\Blueprinter-Editor\Assets\Plugins\BepInEx (reference only)\BepInEx.dll"
$unityEngine = "C:\Program Files (x86)\Steam\steamapps\common\Nuclear Option\NuclearOption_Data\Managed\UnityEngine.dll"
$harmony = "C:\Program Files (x86)\Steam\steamapps\common\Nuclear Option\BepInEx\core\0Harmony.dll"   # HarmonyX, part of BepInEx: SuperBuccaneerAiLowPatch.cs (never shipped)
$editorDll = Join-Path $root "Unity\Blueprinter-Editor\Assets\Blueprinter\Mods\Super Buccaneer S.1A\Plugins\SuperBuccaneer.Runtime.dll"

$tmp = Join-Path ([IO.Path]::GetTempPath()) "superbuccaneer-release"
if (Test-Path $tmp) { Remove-Item -Recurse -Force $tmp }
New-Item -ItemType Directory $tmp | Out-Null
$info = Join-Path $tmp "ReleaseInfo.g.cs"
# The assembly version carries the release version too (NOMNOM: the listed version must match the DLL's metadata).
Set-Content $info -Encoding ascii -Value ("[assembly: System.Reflection.AssemblyVersion(`"$version.0`")] " +
  "[assembly: System.Reflection.AssemblyFileVersion(`"$version.0`")] [assembly: System.Reflection.AssemblyInformationalVersion(`"$version`")] " +
  "namespace SuperBuccaneerS1A { static class ReleaseInfo { public const string Version = `"$version`"; " +
  "public const string Package = `"$($pkg.Name)`"; } }")
$out = Join-Path $tmp "SuperBuccaneer.Runtime.dll"
# 1.3.0: sources listed in local-only.txt (optional; work kept out of a release) stay out of the release DLL, and none
# of their classes may reach it.
$localList = Join-Path $PSScriptRoot "local-only.txt"
$localOnly = @(if (Test-Path $localList) { Get-Content $localList | ForEach-Object { ($_ -replace '#.*$', '').Trim() } | Where-Object { $_ } })
foreach ($n in $localOnly) { if (-not (Test-Path (Join-Path $PSScriptRoot "src\$n"))) { throw "local-only.txt names $n, which is not in src." } }
$localTypes = @($localOnly | ForEach-Object { [regex]::Matches((Get-Content (Join-Path $PSScriptRoot "src\$_") -Raw), '\b(?:class|struct|enum|interface)\s+(\w+)') | ForEach-Object { $_.Groups[1].Value } })
"left out of the release (local only): $($localOnly -join ', ') - types $($localTypes -join ', ')"
$sources = @((Get-ChildItem (Join-Path $PSScriptRoot "src\*.cs") | Where-Object { $localOnly -notcontains $_.Name }).FullName) + $info
# 1.2.1: third-party credits (the CC BY 4.0 takeoff music) travel inside the DLL, so the standalone DLL carries them too
$credits = Join-Path $PSScriptRoot "CREDITS.txt"
if (-not (Test-Path $credits)) { throw "$credits not found." }
& (Join-Path $PSScriptRoot "build-runtime.ps1") -Source $sources -Out $out -Define "SUPER_BUCCANEER_RELEASE" `
  -Reference $bepinex, $unityEngine, $harmony -Resource "$($pkg.FullName),$($pkg.Name)", "$credits,CREDITS.txt"
if ($LASTEXITCODE -ne 0) { throw "Release compile failed ($LASTEXITCODE)." }

# Checks in a child process, so no assembly stays loaded and the file is not locked.
$check = @'
param($dll, $pkgPath, $pkgName, $bepinex, $version, $creditsPath, $localTypes)
$ErrorActionPreference = "Stop"
$m = "C:\Program Files (x86)\Steam\steamapps\common\Nuclear Option\NuclearOption_Data\Managed"
foreach ($d in Get-ChildItem $m -Filter *.dll) { try { if ($d.Name -notmatch '^(mscorlib|System|netstandard)') { $null = [Reflection.Assembly]::LoadFrom($d.FullName) } } catch {} }
$null = [Reflection.Assembly]::LoadFrom($bepinex)
$null = [Reflection.Assembly]::LoadFrom("C:\Program Files (x86)\Steam\steamapps\common\Nuclear Option\BepInEx\core\0Harmony.dll")
$a = [Reflection.Assembly]::Load([IO.File]::ReadAllBytes($dll))
$fail = @()
if ($a.GetName().Name -ne "SuperBuccaneer.Runtime") { $fail += "assembly name is $($a.GetName().Name)" }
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
foreach ($t in "SuperBuccaneerS1A.Systems", "SuperBuccaneerS1A.LaserPod", "SuperBuccaneerS1A.Plugin") { if (-not $a.GetType($t)) { $fail += "missing type $t" } }
# 1.3.0: no type from a local-only source (local-only.txt) in the release
$names = @($a.GetTypes() | ForEach-Object { $_.Name })
foreach ($t in ($localTypes -split ',' | Where-Object { $_ })) { if ($names -contains $t) { $fail += "local-only type $t is in the release" } }
"local-only types absent: " + $localTypes
$p = $a.GetType("SuperBuccaneerS1A.Plugin")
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
powershell -NoProfile -File (Join-Path $root "build-scripts-0.3.3\il-tools\compare-runtime-dll.ps1") -OldDll $editorDll -NewDll $out

# Layout: the plugin folder gets only the release DLL; the loose package moves up one level.
Move-Item -Force $pkg.FullName (Join-Path $Build $pkg.Name)
Get-ChildItem $folder -File | ForEach-Object { "removed from the plugin folder: $($_.Name)"; Remove-Item -Force $_.FullName }
Copy-Item $out (Join-Path $folder "SuperBuccaneer.Runtime.dll")
Copy-Item -Force $credits (Join-Path $Build "CREDITS.txt")   # beside the Readme as well as inside the DLL
$final = Get-Item (Join-Path $folder "SuperBuccaneer.Runtime.dll")
"release: $($final.FullName), $($final.Length) bytes, SHA-256 $((Get-FileHash $final.FullName).Hash)"
Remove-Item -Recurse -Force $tmp
