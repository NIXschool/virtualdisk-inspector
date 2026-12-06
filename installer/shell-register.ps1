# Registers (or updates) the Windows 11 context menu package with a time limit, so the installer can never hang.
# Exit 0 = registered, 1 = failed/timed out (the classic "Show more options" menu stays available).
param([Parameter(Mandatory)] [string] $Msix, [Parameter(Mandatory)] [string] $Dir, [int] $TimeoutSeconds = 90)

$job = Start-Job -ScriptBlock {
    param($m, $d)
    # no -ForceApplicationShutdown: Explorer hosts the menu DLL, waiting for it to "shut down" can block indefinitely
    Add-AppxPackage -Path $m -ExternalLocation $d -ForceUpdateFromAnyVersion -ErrorAction Stop
} -ArgumentList $Msix, $Dir

if (-not (Wait-Job $job -Timeout $TimeoutSeconds)) {
    Stop-Job $job
    Remove-Job $job -Force
    Write-Output "Add-AppxPackage did not finish within $TimeoutSeconds s"
    exit 1
}

try {
    Receive-Job $job -ErrorAction Stop | Out-Null
    exit 0
}
catch {
    Write-Output $_.Exception.Message
    exit 1
}
finally {
    Remove-Job $job -Force -ErrorAction SilentlyContinue
}
