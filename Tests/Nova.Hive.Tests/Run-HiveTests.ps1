# Builds and runs the HIVE tests (Docs\HIVE_Test_Cases.md). Needs no PLC, gateway or MES, and does
# not start the HMI. Example, only the planned downtime rules: .\Run-HiveTests.ps1 PD-A
$msbuild = & "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe" -latest -find 'MSBuild\**\Bin\MSBuild.exe' | Select-Object -First 1
& $msbuild "$PSScriptRoot\Nova.Hive.Tests.csproj" -restore -p:Configuration=Release -v:minimal -nologo
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
& "$PSScriptRoot\bin\Release\net472\Nova.Hive.Tests.exe" @args
exit $LASTEXITCODE
