$ErrorActionPreference = 'Stop'
& dotnet build (Join-Path $PSScriptRoot 'MedicineCraftingbyKuon.csproj') @args
exit $LASTEXITCODE
