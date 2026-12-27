param([string]$GameDir="${env:ProgramFiles(x86)}\Steam\steamapps\common\Cities Skylines II",[switch]$Test,[switch]$NoSync,
      [string]$UnityModProject=[Environment]::GetEnvironmentVariable('CSII_UNITYMODPROJECTPATH','User'))
$ErrorActionPreference='Stop'
Push-Location $PSScriptRoot
$buildLock=$null
try {
# Deployment is enabled only by a maintainer's local Git configuration.
$syncScript=$null
if(!$NoSync -and (Test-Path .git) -and (Get-Command git -ErrorAction SilentlyContinue)){
    $syncScript=git config --local --get dynamicreflections.syncScript
    if($syncScript){
        if(![IO.Path]::IsPathRooted($syncScript) -or !(Test-Path -LiteralPath $syncScript -PathType Leaf)){throw 'Invalid sync script'}
        $Test=$true
    }
}
$managed=Join-Path $GameDir 'Cities2_Data\Managed'
if (!(Test-Path "$managed\Game.dll")) { throw 'Specify -GameDir for Cities Skylines II' }
$out=Join-Path $PSScriptRoot 'Mods\ArthaixGlass'
$build=Join-Path $PSScriptRoot 'obj'
New-Item -ItemType Directory -Force -Path $build,$out | Out-Null
$buildLock=[IO.File]::Open("$build\build.lock",'OpenOrCreate','ReadWrite','None')
$analyzers=@()
if($UnityModProject){
    # Match the game's Mod.props and Mod.targets on machines with the SDK installed.
    $processor=Join-Path $GameDir 'Cities2_Data\Content\Game\.ModdingToolchain\ModPostProcessor\ModPostProcessor.exe'
    $entities=[Environment]::GetEnvironmentVariable('CSII_ENTITIESVERSION','User')
    $generators=Join-Path $UnityModProject "Library\PackageCache\com.unity.entities@$entities\Unity.Entities\SourceGenerators"
    if(!(Test-Path -LiteralPath $processor) -or !(Test-Path -LiteralPath "$generators\SystemGenerator.dll")){
        throw 'Missing ModPostProcessor or Unity Entities generators. Prepare the CS2 Unity mod project first.'
    }
    $analyzers=Get-ChildItem -LiteralPath $generators -Filter '*.dll' | ForEach-Object { "/analyzer:$($_.FullName)" }
}
$fxc=(Get-ChildItem "${env:ProgramFiles(x86)}\Windows Kits\10\bin\*\x64\fxc.exe" | Sort-Object FullName -Descending | Select-Object -First 1).FullName
$vs=& "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe" -latest -products '*' -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
if (!$vs -or !$fxc) { throw 'MSVC x64 and Windows SDK required' }
& $fxc /nologo /T ps_5_0 /E PS /O3 /Fh obj\ps.h /Vn pixelCode src\Glass.hlsl
if ($LASTEXITCODE) {throw 'Pixel shader build failed'}
& $fxc /nologo /T ps_5_0 /E PerspectivePS /O3 /Fh obj\lens.h /Vn lensCode src\Perspective.hlsl
if ($LASTEXITCODE) {throw 'Perspective shader build failed'}
& $fxc /nologo /T ps_5_0 /E WaterPS /O3 /Fh obj\water.h /Vn waterCode src\Water.hlsl
if ($LASTEXITCODE) {throw 'Water shader build failed'}
& $fxc /nologo /T ps_5_0 /E CapturePS /O3 /Fh obj\capture.h /Vn captureCode src\Glass.hlsl
if ($LASTEXITCODE) {throw 'Surround shader build failed'}
& $fxc /nologo /T vs_5_0 /E VS /O3 /Fh obj\vs.h /Vn vertexCode src\Glass.hlsl
if ($LASTEXITCODE) {throw 'Vertex shader build failed'}
$cmd=@"
@echo off
call "$vs\VC\Auxiliary\Build\vcvars64.bat" >nul || exit /b 1
cl /nologo /std:c++17 /EHsc /O2 /MT /W4 /Iobj /LD src\Render.cpp /Foobj\Render.obj /link /Brepro /OUT:Mods\ArthaixGlass\GlassD3D11.bin /IMPLIB:obj\Glass.lib || exit /b 1
"@
if($Test){
    $cmd+="`r`ncl /nologo /std:c++17 /EHsc /O2 /MT /Iobj src\Test.cpp /Foobj\Test.obj /Feobj\Test.exe /link d3d11.lib || exit /b 1`r`nobj\Test.exe || exit /b 1"
}
Set-Content -Path obj\compile.cmd -Value $cmd -Encoding ASCII
& .\obj\compile.cmd | Tee-Object -FilePath "$build\compile.log"
if ($LASTEXITCODE) {throw 'Native build or test failed'}
$csc=Join-Path (Split-Path (Get-Command dotnet).Source) "sdk\$(dotnet --version)\Roslyn\bincore\csc.dll"
$refs=@('mscorlib','netstandard','System','System.Core','System.Runtime','Game','Unity.Entities','Unity.Collections','Unity.Mathematics','Unity.Burst','UnityEngine','UnityEngine.CoreModule','UnityEngine.IMGUIModule','UnityEngine.InputLegacyModule','Unity.InputSystem','Unity.RenderPipelines.HighDefinition.Runtime','Unity.RenderPipelines.Core.Runtime','Colossal.Core','Colossal.IO.AssetDatabase','Colossal.Logging','Colossal.PSI.Common')
$fx="$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
$desktop=@('/nologo','/nostdlib+',"/reference:$fx\mscorlib.dll","/reference:$fx\System.dll","/reference:$fx\System.Core.dll","/reference:$fx\System.Drawing.dll",'/codepage:65001','/optimize+')
$refs+=@('UnityEngine.TextRenderingModule','UnityEngine.ImageConversionModule','Colossal.Localization')
$argsList=$refs | ForEach-Object { "/reference:$managed\$_.dll" }
& dotnet $csc /nologo /nostdlib+ /codepage:65001 /resource:src\Panel.tsv,Panel.tsv /target:library /deterministic+ /langversion:latest /optimize+ "/out:$out\ArthaixGlass.dll" $argsList $analyzers src\Lifecycle.cs src\Mod.cs src\KeyBindings.cs src\Native.cs src\Panel.cs src\Localization.cs src\SuitePanel.cs src\Perspective.cs src\Windows.cs src\Water.cs src\Options.cs src\SunAngles.cs src\Surround.cs src\SunControl.cs
if ($LASTEXITCODE) {throw 'Managed build failed'}
if($UnityModProject){
    $postArgs=@('PostProcess',"$out\ArthaixGlass.dll",'-u',$UnityModProject)
    foreach($ref in $refs){$postArgs+=@('-r',"$managed\$ref.dll")}
    & $processor @postArgs -p Windows -v
    if($LASTEXITCODE){throw 'CS2 mod post-processing failed'}
}
$assembly=[Reflection.AssemblyName]::GetAssemblyName("$out\ArthaixGlass.dll")
if($assembly.Version -eq [Version]'0.0.0.0'){throw 'Missing mod assembly version'}
Write-Output "Managed assembly $($assembly.Name) $($assembly.Version)"
if($Test){
    # ModManager uses GetUninitializedObject. Instance initializers are skipped.
    $null=[Reflection.Assembly]::LoadFrom("$managed\Colossal.Mono.Cecil.dll")
    $module=[Colossal.Mono.Cecil.AssemblyDefinition]::ReadAssembly("$out\ArthaixGlass.dll")
    try{
        $mod=$module.MainModule.GetType('ArthaixGlass.Mod')
        $ctor=$mod.Methods | Where-Object Name -eq '.ctor'
        if(!$mod -or !$ctor -or ($ctor.Body.Instructions | Where-Object { $_.OpCode.Name -eq 'stfld' })){
            throw 'IMod must initialize instance fields in OnLoad'
        }
        if($mod.Methods | Where-Object Name -eq '.cctor'){throw 'IMod cannot have a static initializer'}
        foreach($entry in 'OnLoad','OnDispose'){
            $method=$mod.Methods | Where-Object Name -eq $entry
            if(!$method -or !($method.Body.ExceptionHandlers | Where-Object {
                $_.CatchType.FullName -eq 'System.Exception' -and $_.TryStart.Offset -eq 0
            })){throw "IMod.$entry must guard its entire entry point"}
        }
        Write-Output 'PASS constructor-free mod initialization'
    }finally{$module.Dispose()}
    & dotnet $csc $desktop /out:obj\LifecycleTest.exe src\Lifecycle.cs src\LifecycleTest.cs
    if($LASTEXITCODE){throw 'Lifecycle tests failed to compile'}
    & .\obj\LifecycleTest.exe
    if($LASTEXITCODE){throw 'Lifecycle isolation tests failed'}
    & dotnet $csc $desktop /resource:src\Panel.tsv,Panel.tsv /out:obj\PanelTest.exe src\PanelTest.cs src\SuitePanel.cs src\Options.cs src\SunAngles.cs src\Localization.cs
    if($LASTEXITCODE){throw 'Panel tests failed to compile'}
    & .\obj\PanelTest.exe | Tee-Object -FilePath "$build\panel.log"
    if($LASTEXITCODE){throw 'Panel tests failed'}
}
if($syncScript){
    & .\obj\Test.exe hardware | Tee-Object -FilePath "$build\hardware.log"
    if($LASTEXITCODE){throw 'Hardware tests failed'}
    & $syncScript -Project $PSScriptRoot
    if(!$?){throw 'Release synchronization failed'}
}
} finally {
    if($buildLock){$buildLock.Dispose()}
    Pop-Location
}
