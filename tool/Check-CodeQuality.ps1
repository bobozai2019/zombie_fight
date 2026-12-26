[CmdletBinding(DefaultParameterSetName='Check')]
param(
    [Parameter(Mandatory,ParameterSetName='Freeze')][switch]$Freeze,
    [Parameter(Mandatory,ParameterSetName='Check')][string]$Task,
    [Parameter(Mandatory,ParameterSetName='Check')][string]$Baseline,
    [Parameter(ParameterSetName='Check')][ValidateSet('L0','L1','L2','L3','L4')][string]$Level='L0',
    [Parameter(ParameterSetName='Check')][string]$Folder
)
$ErrorActionPreference = 'Stop'
$gate = Join-Path $PSScriptRoot 'quality\gate.py'
if ($Freeze) {
    & python -B -X utf8 $gate --freeze
} else {
    $options = @('--task',$Task,'--baseline',$Baseline,'--level',$Level)
    if ($Folder) { $options += @('--folder',$Folder) }
    & python -B -X utf8 $gate @options
}
exit $LASTEXITCODE
