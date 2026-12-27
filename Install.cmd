@echo off
setlocal
cd /d "%~dp0"
echo Dynamic Reflections 0.8.7 - local installation for Cities Skylines II
set "upgrade=0"
set "dest=%USERPROFILE%\AppData\LocalLow\Colossal Order\Cities Skylines II\Mods\ArthaixGlass"
if not exist "Mods\ArthaixGlass\ArthaixGlass.dll" goto missing
if not exist "Mods\ArthaixGlass\GlassD3D11.bin" goto missing
if not exist "%USERPROFILE%\AppData\LocalLow\Colossal Order\Cities Skylines II\Mods\" goto missing
powershell.exe -NoProfile -NonInteractive -Command "if(Get-Process -Name Cities2 -ErrorAction SilentlyContinue){exit 1};exit 0"
if errorlevel 1 (
  echo Close Cities Skylines II first.
  goto failed
)
if exist "%dest%\" goto update
mkdir "%dest%" || goto failed
goto install
:update
fc /b "Mods\ArthaixGlass\GlassD3D11.bin" "%dest%\GlassD3D11.bin" >nul 2>nul
if errorlevel 1 goto checkold
fc /b "Mods\ArthaixGlass\ArthaixGlass.dll" "%dest%\ArthaixGlass.dll" >nul 2>nul
if not errorlevel 1 goto success
:checkold
powershell.exe -NoProfile -NonInteractive -Command "$ErrorActionPreference='Stop'; $p=$env:dest; foreach($x in @($p,($p+'\ArthaixGlass.dll'),($p+'\GlassD3D11.bin'))){if((Get-Item -LiteralPath $x).Attributes -band [IO.FileAttributes]::ReparsePoint){exit 2}}; $dll=[BitConverter]::ToString([Security.Cryptography.SHA256]::Create().ComputeHash([IO.File]::ReadAllBytes($p+'\ArthaixGlass.dll'))).Replace('-',''); $bin=[BitConverter]::ToString([Security.Cryptography.SHA256]::Create().ComputeHash([IO.File]::ReadAllBytes($p+'\GlassD3D11.bin'))).Replace('-',''); if($dll -eq '7D89E108401C2D4890BB9D1CC11B349AE5AC650D19162ECBE70C4DA1E516B62A' -and $bin -eq '0067EA28BE3F29D0C57066E91F0553C9E8AD724C67769F1BCF15F0C22738BAB6'){exit 86}; if($dll -eq '58130C156FFDD707F38FB16DD4AE15C2A7E0D032206716A6C57C53BC38B907DC' -and $bin -eq '0067EA28BE3F29D0C57066E91F0553C9E8AD724C67769F1BCF15F0C22738BAB6'){exit 85}; if($dll -eq '261E912B6DC3AE5FABEF3D734FEADEE35B1B35167CF732B04B4982584BB2BDAF' -and $bin -eq '29A7934FE3158D6F6862A4D7CCCB0B4C6E72D23469727B1065197FEE75987347'){exit 84}; if($dll -eq 'F2B2169DF9535D7C735DEBC04947E2FB167E94F3C141461D9095367A9B5A315A' -and $bin -eq '48C136794FD24A3004AEA6770620EBE4063562ED2DE810451556F6F116FB0BAC'){exit 83}; if($dll -eq '723208DA6B535BF6001698C6E89CDC6FEFEC136E40C55B38440FF5A0C7F95641' -and $bin -eq '6C8C397EB977C9579DFD122995E8B5B1D7BDC6754EBE332E59E5EF2092AB858E'){exit 82}; if($dll -eq 'C24ACB0C5FA12AC9DA8845EDD091DE6A59136D3C8ABBD2FFB07EA2B599E22276' -and $bin -eq 'DE76A5F079DB03D942DFDD6395E40BBFC521525958B5979BB4DB1B1ECF8805A2'){exit 81}; if($dll -eq '47C9984CCAA24E5A9258CC7C27DD0B0866576C84335C7578D3A2FDF616FC120D' -and $bin -eq '2F832BD1E07D70F0356FCD2E62D6DBFFAEA52DA9FE5BFE6EA47C5D633F57B874'){exit 80}; if($dll -eq '192DDF9B662BE31C7EFDE26511447AB9DC40A1AEEF8C882126A0CA107B3AA3B7' -and $bin -eq 'F4993CD753BCFABA07BC862E58EFFB61B0CD14EDB36BDB9DE02992116A8C2421'){exit 71}; if($dll -eq '70327DB6A555B420964DFA654ED930365D286913B738A3D91939587D20B06A82' -and $bin -eq '65660C38474E76B420EFF8A8159BEC8129007FCC7DC91B56D600E3E44C1400C6'){exit 70}; if($dll -eq '81B2415BC82EC40C16D087C56E8CAFED6361ADD856E50ADCE560069370AEB058' -and $bin -eq '0555843D6946BD8E336D1FCE575167F9867CC116EA99A995CA8271B4FC26C9E0'){exit 60}; if($dll -eq '762FFE73B96DE5B3042A1F45E9EC06960B60D52261F36C99544D4AF338534C14' -and $bin -eq '4E7255B94C613AE55EDCDB604BC148770C416FF9376274BAC6477BC169F9BB3E'){exit 50}; if($dll -eq '429820FE750F473C4BC8A5F5F57DA4A9A187653415FA26384DE307678AD5BF18' -and $bin -eq '6C75684F016FA0F156BBF2C5B259ADF2CA24B577D38B0F160D1FC98857112A39'){exit 40}; if($dll -eq '57D52DBE0CEDD1097B5C83B4E1976C911092F71E5148B6B6051B81151F9E38E1' -and $bin -eq '05CF3E473C75F701CCB7A3F11CD085BFB32277C4DDD3ECF0F7E84A74197F55DB'){exit 30}; if($dll -eq '6E0977B113EBD8A948C5D415FA283BB91AED2FBD5BECB1E7A405B060D6986A08' -and $bin -eq '0AFE0F59ED4DBF8061569BD40200DF9B779CCAC8A473346B1EFCE36A6D706070'){exit 20}; if($dll -eq '3A30F7D921C6EAEFCCEC48385F9300DC7DFD996CBE6176346DB4C03A01A1C7A9' -and $bin -eq '41DBF76D8C2FD8489A93AAD38B57F786ECD261ABB2992C7DCC7BE3A119D621C8'){exit 10};exit 2"
set "result=%errorlevel%"
set "previous="
if "%result%"=="86" set "previous=0.8.6"
if "%result%"=="85" set "previous=0.8.5"
if "%result%"=="84" set "previous=0.8.4"
if "%result%"=="83" set "previous=0.8.3"
if "%result%"=="82" set "previous=0.8.2"
if "%result%"=="81" set "previous=0.8.1"
if "%result%"=="80" set "previous=0.8.0"
if "%result%"=="71" set "previous=0.7.1"
if "%result%"=="70" set "previous=0.7.0"
if "%result%"=="60" set "previous=0.6.0"
if "%result%"=="50" set "previous=0.5.0"
if "%result%"=="40" set "previous=0.4.0"
if "%result%"=="30" set "previous=0.3.0"
if "%result%"=="20" set "previous=0.2.0"
if "%result%"=="10" set "previous=0.1.0"
if not defined previous (
  echo Unknown installation. No files were replaced.
  goto failed
)
set "backup=%USERPROFILE%\AppData\LocalLow\Colossal Order\Cities Skylines II\ModsData\ArthaixGlass\backup-%previous%"
if not exist "%backup%\" mkdir "%backup%" || goto failed
for %%F in (ArthaixGlass.dll GlassD3D11.bin) do (
  if not exist "%backup%\%%F" copy /b /v /-y "%dest%\%%F" "%backup%\%%F" >nul || goto failed
  fc /b "%backup%\%%F" "%dest%\%%F" >nul || goto failed
)
set "upgrade=1"
echo Backup verified in "%backup%"
:install
for %%F in (GlassD3D11.bin ArthaixGlass.dll) do (
  copy /b /v /y "Mods\ArthaixGlass\%%F" "%dest%\%%F" >nul || goto rollback
  fc /b "Mods\ArthaixGlass\%%F" "%dest%\%%F" >nul || goto rollback
)
:success
echo Installed and verified. Load a city, then press Ctrl+Shift+X.
echo %dest%
if /I not "%~1"=="quiet" pause
exit /b 0
:rollback
if "%upgrade%"=="1" (
  echo Restoring previous build from "%backup%"
  for %%F in (GlassD3D11.bin ArthaixGlass.dll) do copy /b /v /y "%backup%\%%F" "%dest%\%%F" >nul
)
goto failed
:missing
echo Extract the complete archive and check that CS2 has a local Mods folder.
:failed
echo Installation did not complete.
if /I not "%~1"=="quiet" pause
exit /b 1
