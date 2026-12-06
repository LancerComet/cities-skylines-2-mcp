$ErrorActionPreference = 'Stop'
$taskRepo = Split-Path -Parent $PSScriptRoot
Add-Type -Path @(
    (Join-Path $taskRepo 'CS2MCP.Bridge/GridPlanValidation.cs'),
    (Join-Path $PSScriptRoot 'GridPlanValidationTests.cs')
)
$taskChecks = [CS2MCP.GridPlanValidationTests]::Run()
Write-Output "$taskChecks grid planning regression checks passed."
