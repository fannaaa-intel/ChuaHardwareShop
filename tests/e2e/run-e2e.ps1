# Runs the Plan.md section 11 end-to-end scenario against a THROWAWAY database (chua_hardware_shop_e2e).
# The real chua_hardware_shop database is never touched.
#
# Needs: XAMPP MySQL running, the app built (Debug or Release), Visual Studio 2022 (for the Roslyn VB compiler).
# Usage (from the repo root):  powershell -ExecutionPolicy Bypass -File tests\e2e\run-e2e.ps1 [-Configuration Release]

param(
    [string]$Configuration = "Debug",
    [string]$MySqlBin = "C:\xampp\mysql\bin"
)
$ErrorActionPreference = "Stop"
$root = Resolve-Path (Join-Path $PSScriptRoot "..\..")
$bin = Join-Path $root "src\ChuaHardwareShop\bin\$Configuration"
$work = Join-Path $env:TEMP "chua-e2e"
$vbc = Get-ChildItem "C:\Program Files\Microsoft Visual Studio\2022\*\MSBuild\Current\Bin\Roslyn\vbc.exe" | Select-Object -First 1

if (-not (Test-Path (Join-Path $bin "ChuaHardwareShop.exe"))) { throw "Build the solution ($Configuration) first: $bin" }
if (-not $vbc) { throw "vbc.exe (Visual Studio 2022) not found." }

New-Item -ItemType Directory -Force $work | Out-Null
Copy-Item (Join-Path $bin "*.dll"), (Join-Path $bin "ChuaHardwareShop.exe") $work -Force

# 1. Fresh copy of schema + seed under the e2e name.
foreach ($f in "01_schema.sql", "02_seed.sql") {
    $sql = (Get-Content (Join-Path $root "database\$f") -Raw -Encoding UTF8) -replace "chua_hardware_shop", "chua_hardware_shop_e2e"
    [IO.File]::WriteAllText((Join-Path $work $f), $sql, (New-Object Text.UTF8Encoding($false)))
    cmd /c "`"$MySqlBin\mysql.exe`" -uroot --default-character-set=utf8mb4 < `"$(Join-Path $work $f)`""
    if ($LASTEXITCODE -ne 0) { throw "Import of $f failed." }
}

# 2. Config pointing at the e2e database.
$cfg = (Get-Content (Join-Path $bin "ChuaHardwareShop.exe.config") -Raw) -replace "Database=chua_hardware_shop;", "Database=chua_hardware_shop_e2e;"
[IO.File]::WriteAllText((Join-Path $work "E2E.exe.config"), $cfg)

# 3. Compile and run.
Push-Location $work
try {
    & $vbc.FullName -nologo -target:exe -out:E2E.exe -r:ChuaHardwareShop.exe -r:MySqlConnector.dll -r:System.Data.dll `
        -r:System.Data.DataSetExtensions.dll -r:System.Core.dll -r:System.Windows.Forms.dll -r:System.Drawing.dll `
        "-imports:System,System.Linq,System.Collections.Generic,System.Data" (Join-Path $PSScriptRoot "E2E.vb")
    if ($LASTEXITCODE -ne 0) { throw "Compile failed." }
    & .\E2E.exe
    exit $LASTEXITCODE
} finally {
    Pop-Location
}
