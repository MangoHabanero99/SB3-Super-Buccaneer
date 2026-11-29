# Compile SuperBuccaneer.Runtime.dll from SuperBuccaneerSystems.cs with Unity 2022.3.62f2's bundled Roslyn.
# The DLL references only mscorlib, System.Core and five UnityEngine modules (game types are reached by reflection),
# matching the 0.11.5 DLL's reference list. Usage: build-runtime.ps1 <source.cs>[,<more.cs>] <out.dll>
# 0.11.34: several sources (SuperBuccaneerSystems.cs and SuperBuccaneerLaserPod.cs), e.g.
#   & .\build-runtime.ps1 -Source (Get-ChildItem src\*.cs).FullName -Out <out.dll>
# 0.11.34 single-DLL release: optional -Define, -Reference (extra assemblies) and -Resource ("path,logicalName"),
# used by build-release.ps1. The editor build passes none of them.
param([string[]]$Source, [string]$Out, [string[]]$Define = @(), [string[]]$Reference = @(), [string[]]$Resource = @())
$u = "C:\Program Files\Unity\Hub\Editor\2022.3.62f2\Editor\Data"
# references: the installed game's player assemblies (read only), so the DLL binds to mscorlib like the 0.11.5 build
$g = "C:\Program Files (x86)\Steam\steamapps\common\Nuclear Option\NuclearOption_Data\Managed"
$refs = @("$g\mscorlib.dll", "$g\netstandard.dll", "$g\System.dll", "$g\System.Core.dll",
          "$g\UnityEngine.CoreModule.dll", "$g\UnityEngine.AnimationModule.dll", "$g\UnityEngine.ParticleSystemModule.dll",
          "$g\UnityEngine.PhysicsModule.dll", "$g\UnityEngine.AudioModule.dll") + $Reference
$args = @("$u\DotNetSdkRoslyn\csc.dll", "-nologo", "-noconfig", "-nostdlib+", "-target:library", "-langversion:9", "-optimize+",
          "-deterministic", "-debug-", "-warn:0", "-out:$Out") + ($refs | ForEach-Object { "-reference:$_" }) +
          ($Define | ForEach-Object { "-define:$_" }) + ($Resource | ForEach-Object { "-resource:$_" }) + @($Source)
& "$u\NetCoreRuntime\dotnet.exe" @args
exit $LASTEXITCODE
