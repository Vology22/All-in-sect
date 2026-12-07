[CmdletBinding()]
param(
    [Parameter(Mandatory)]
    [string] $Email,
    [uri] $Server = 'http://127.0.0.1:5077'
)

$ErrorActionPreference = 'Stop'
if (!$Server.IsAbsoluteUri -or
    ($Server.Scheme -ne 'https' -and ($Server.Scheme -ne 'http' -or !$Server.IsLoopback)) -or
    $Server.UserInfo -or $Server.Query -or $Server.Fragment) {
    throw 'Use an HTTPS server address or HTTP on localhost.'
}

$base = $Server.AbsoluteUri.TrimEnd('/')
$password = Read-Host 'Game password' -MaskInput
try {
    $login = Invoke-RestMethod -Uri "$base/auth/login" -Method Post -MaximumRedirection 0 `
        -ContentType 'application/json' -Body (@{ email = $Email; password = $password } | ConvertTo-Json -Compress)
} finally {
    $password = $null
}

try {
    $permanentToken = Read-Host 'Permanent BRS token' -MaskInput
    $authHeaders = @{ Authorization = "Bearer $($login.token)" }
    try {
        Invoke-RestMethod -Uri "$base/brs/import" -Method Post -MaximumRedirection 0 `
            -Headers $authHeaders -ContentType 'application/json' `
            -Body (@{ token = $permanentToken } | ConvertTo-Json -Compress)
    } finally {
        $permanentToken = $null
    }
} finally {
    if ($authHeaders) {
        try {
            Invoke-RestMethod -Uri "$base/auth/logout" -Method Post -MaximumRedirection 0 -Headers $authHeaders | Out-Null
        } catch {
            Write-Verbose 'Could not close the temporary session.'
        }
    }
}
