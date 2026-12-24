param(
    [Parameter(Mandatory = $true)]
    [ValidateSet("Status", "Enable", "Disable")]
    [string] $Action,

    [Parameter(Mandatory = $true)]
    [ValidateNotNullOrEmpty()]
    [string] $InstanceId
)

$ErrorActionPreference = "Stop"

try {
    $device = Get-PnpDevice -Class Display -InstanceId $InstanceId -ErrorAction Stop
    if ($null -eq $device) {
        throw "No se encontró el dispositivo de clase Display con InstanceId exacto: $InstanceId"
    }

    switch ($Action) {
        "Status" {
            if ($device.Status -eq "OK") {
                Write-Output "Enabled"
            }
            else {
                Write-Output "Disabled"
            }
        }
        "Enable" {
            Enable-PnpDevice -InstanceId $InstanceId -Confirm:$false -ErrorAction Stop
        }
        "Disable" {
            Disable-PnpDevice -InstanceId $InstanceId -Confirm:$false -ErrorAction Stop
        }
    }
    exit 0
}
catch {
    [Console]::Error.WriteLine($_.Exception.Message)
    exit 1
}
