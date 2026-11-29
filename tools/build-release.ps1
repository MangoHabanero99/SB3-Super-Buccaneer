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
$sources = @((Get-ChildItem (Join-Path $PSScriptRoot "src\*.cs")).FullName) + $info
& (Join-Path $PSScriptRoot "build-runtime.ps1") -Source $sources -Out $out -Define "SUPER_BUCCANEER_RELEASE" `
  -Reference $bepinex, $unityEngine -Resource "$($pkg.FullName),$($pkg.Name)"
if ($LASTEXITCODE -ne 0) { throw "Release compile failed ($LASTEXITCODE)." }

# Checks in a child process, so no assembly stays loaded and the file is not locked.
$check = @'
param($dll, $pkgPath, $pkgName, $bepinex, $version)
$ErrorActionPreference = "Stop"
$m = "C:\Program Files (x86)\Steam\steamapps\common\Nuclear Option\NuclearOption_Data\Managed"
foreach ($d in Get-ChildItem $m -Filter *.dll) { try { if ($d.Name -notmatch '^(mscorlib|System|netstandard)') { $null = [Reflection.Assembly]::LoadFrom($d.FullName) } } catch {} }
$null = [Reflection.Assembly]::LoadFrom($bepinex)
$a = [Reflection.Assembly]::Load([IO.File]::ReadAllBytes($dll))
$fail = @()
if ($a.GetName().Name -ne "SuperBuccaneer.Runtime") { $fail += "assembly name is $($a.GetName().Name)" }
"assembly version: " + $a.GetName().Version
if ($a.GetName().Version.ToString() -ne "$version.0") { $fail += "assembly version is $($a.GetName().Version), not $version.0" }
$res = @($a.GetManifestResourceNames())
"resources: " + ($res -join ", ")
if ($res.Count -ne 1 -or $res[0] -ne $pkgName) { $fail += "expected exactly the resource $pkgName" }
$s = $a.GetManifestResourceStream($pkgName)
$sha = [Security.Cryptography.SHA256]::Create()
$h1 = [BitConverter]::ToString($sha.ComputeHash($s)) -replace '-'; $s.Close()
$h2 = (Get-FileHash $pkgPath -Algorithm SHA256).Hash
"embedded package SHA-256 $h1, file $h2"
if ($h1 -ne $h2) { $fail += "embedded package differs from the file" }
foreach ($t in "SuperBuccaneerS1A.Systems", "SuperBuccaneerS1A.LaserPod", "SuperBuccaneerS1A.Plugin") { if (-not $a.GetType($t)) { $fail += "missing type $t" } }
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
powershell -NoProfile -File $checkPs $out $pkg.FullName $pkg.Name $bepinex $version
if ($LASTEXITCODE -ne 0) { throw "Release checks failed." }
"--- compared with the editor copy ($editorDll):"
powershell -NoProfile -File (Join-Path $root "build-scripts-0.3.3\il-tools\compare-runtime-dll.ps1") -OldDll $editorDll -NewDll $out

# Layout: the plugin folder gets only the release DLL; the loose package moves up one level.
Move-Item -Force $pkg.FullName (Join-Path $Build $pkg.Name)
Get-ChildItem $folder -File | ForEach-Object { "removed from the plugin folder: $($_.Name)"; Remove-Item -Force $_.FullName }
Copy-Item $out (Join-Path $folder "SuperBuccaneer.Runtime.dll")
$final = Get-Item (Join-Path $folder "SuperBuccaneer.Runtime.dll")
"release: $($final.FullName), $($final.Length) bytes, SHA-256 $((Get-FileHash $final.FullName).Hash)"
Remove-Item -Recurse -Force $tmp
