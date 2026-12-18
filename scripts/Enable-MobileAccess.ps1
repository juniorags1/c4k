param(
    [string]$Address,
    [ValidateRange(1024,65535)][int]$Port = 48243,
    [string]$DataDirectory = $(if($env:C4K_DATA_DIR){$env:C4K_DATA_DIR}else{Join-Path $env:LOCALAPPDATA 'C4K'}),
    [switch]$TrustCurrentUser,
    [switch]$OpenFirewall
)
$ErrorActionPreference = 'Stop'
$addonPort = if ($env:C4K_ADDON_PORT) { [int]$env:C4K_ADDON_PORT } else { 48240 }
$adminPort = if ($env:C4K_ADMIN_PORT) { [int]$env:C4K_ADMIN_PORT } else { 48241 }
if ($Port -eq $addonPort -or $Port -eq $adminPort) { throw 'Use uma porta diferente do addon e do painel local.' }
if (!$Address) {
    $Address = Get-NetIPAddress -AddressFamily IPv4 | Where-Object { $_.IPAddress -like '192.168.*' -or $_.IPAddress -like '10.*' -or $_.IPAddress -match '^172\.(1[6-9]|2[0-9]|3[01])\.' } | Sort-Object InterfaceMetric | Select-Object -First 1 -ExpandProperty IPAddress
}
$ip = $null
if (![Net.IPAddress]::TryParse($Address, [ref]$ip) -or $ip.AddressFamily -ne [Net.Sockets.AddressFamily]::InterNetwork -or
    !([Net.IPAddress]::IsLoopback($ip) -or $Address -like '10.*' -or $Address -like '192.168.*' -or $Address -match '^172\.(1[6-9]|2[0-9]|3[01])\.')) { throw 'Informe um IPv4 privado do PC.' }
if (!(Get-NetIPAddress -AddressFamily IPv4 | Where-Object IPAddress -eq $Address) -and $Address -ne '127.0.0.1') { throw 'O IP deve pertencer a este PC.' }
New-Item -ItemType Directory -Path $DataDirectory -Force | Out-Null
$configPath = Join-Path $DataDirectory 'mobile-tls.json'
$config = if (Test-Path -LiteralPath $configPath) { Get-Content -LiteralPath $configPath -Raw | ConvertFrom-Json } else { $null }
if ((Get-NetTCPConnection -LocalPort $Port -State Listen -ErrorAction SilentlyContinue) -and (!$config -or $config.Port -ne $Port)) { throw 'Porta HTTPS ocupada. Escolha outra porta.' }
$root = if ($config) { Get-Item -LiteralPath "Cert:/CurrentUser/My/$($config.RootThumbprint)" -ErrorAction SilentlyContinue } else { $null }
if (!$root -or !$root.HasPrivateKey -or $root.NotAfter -lt (Get-Date).AddYears(1)) {
    $root = New-SelfSignedCertificate -Type Custom -Subject 'CN=C4K Mobile Root CA' -FriendlyName 'C4K Mobile Root CA' -CertStoreLocation Cert:/CurrentUser/My -KeyAlgorithm RSA -KeyLength 3072 -HashAlgorithm SHA256 -KeyExportPolicy NonExportable -KeyUsage CertSign,CRLSign -NotAfter (Get-Date).AddYears(5) -TextExtension @('2.5.29.19={critical}{text}ca=1&pathlength=0')
}
$server = if ($config -and $config.Address -eq $Address -and $config.RootThumbprint -eq $root.Thumbprint) { Get-Item -LiteralPath "Cert:/CurrentUser/My/$($config.CertificateThumbprint)" -ErrorAction SilentlyContinue } else { $null }
if (!$server -or !$server.HasPrivateKey -or $server.NotAfter -lt (Get-Date).AddDays(30)) {
    $server = New-SelfSignedCertificate -Type Custom -Subject 'CN=C4K Mobile Server' -FriendlyName "C4K Mobile $Address" -Signer $root -CertStoreLocation Cert:/CurrentUser/My -KeyAlgorithm RSA -KeyLength 2048 -HashAlgorithm SHA256 -KeyExportPolicy NonExportable -KeyUsage DigitalSignature,KeyEncipherment -NotAfter (Get-Date).AddDays(365) -TextExtension @("2.5.29.17={text}IPAddress=$Address", '2.5.29.37={text}1.3.6.1.5.5.7.3.1', '2.5.29.19={critical}{text}ca=0')
}
$certDir = Join-Path $DataDirectory 'certificates'
New-Item -ItemType Directory -Path $certDir -Force | Out-Null
$publicFile = Join-Path $certDir 'C4K-Mobile-Root-CA.crt'
Export-Certificate -Cert $root -FilePath $publicFile -Type CERT -Force | Out-Null
if ($TrustCurrentUser) {
    & certutil.exe -user -f -addstore Root $publicFile | Out-Null
    if ($LASTEXITCODE -ne 0) { throw 'Não foi possível confiar na CA pública nesta conta Windows.' }
}
$json = @{ Address=$Address; Port=$Port; CertificateThumbprint=$server.Thumbprint; RootThumbprint=$root.Thumbprint } | ConvertTo-Json
[IO.File]::WriteAllText($configPath + '.tmp', $json, [Text.UTF8Encoding]::new($false))
Move-Item -LiteralPath ($configPath + '.tmp') -Destination $configPath -Force
if ($OpenFirewall) {
    try {
        $ruleName = "C4K-Mobile-HTTPS-$Port"
        if (!(Get-NetFirewallRule -Name $ruleName -ErrorAction SilentlyContinue)) {
            New-NetFirewallRule -Name $ruleName -DisplayName "C4K Mobile HTTPS $Port" -Direction Inbound -Action Allow -Protocol TCP -LocalAddress $Address -LocalPort $Port -RemoteAddress LocalSubnet -Profile Private | Out-Null
        } else {
            Get-NetFirewallRule -Name $ruleName | Set-NetFirewallRule -Enabled True -Profile Private -Action Allow
            Get-NetFirewallRule -Name $ruleName | Get-NetFirewallAddressFilter | Set-NetFirewallAddressFilter -LocalAddress $Address -RemoteAddress LocalSubnet
        }
        Write-Output 'Firewall configurado somente para rede privada e sub-rede local.'
    } catch { Write-Warning 'Firewall não alterado. Execute este script como administrador com -OpenFirewall, mantendo a mesma conta Windows.' }
}
$sha = [Security.Cryptography.SHA256]::Create()
try { $fingerprint = [BitConverter]::ToString($sha.ComputeHash($root.RawData)).Replace('-','') } finally { $sha.Dispose() }
Write-Output "HTTPS móvel preparado: https://${Address}:$Port/admin/"
Write-Output "CA pública: $publicFile"
Write-Output "SHA-256: $fingerprint"
Write-Output "Servidor válido até $($server.NotAfter.ToString('yyyy-MM-dd')). Reinicie o C4K. Links Stremio não foram alterados."
