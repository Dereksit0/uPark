# Prepara y sirve uPark por HTTPS en tu red local para probar en un iPhone (cámara y GPS exigen HTTPS de confianza).
# Requisitos: Supabase local arriba (`supabase start`) y el iPhone en la misma red Wi-Fi que esta PC.
# Uso:  powershell -ExecutionPolicy Bypass -File scripts/dev-iphone.ps1 [-Puerto 5443]
param([int]$Puerto = 5443)
$ErrorActionPreference = 'Stop'
Set-Location (Split-Path $PSScriptRoot -Parent)
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'

# IP local (se descartan adaptadores virtuales de Docker/WSL/Hyper-V)
$ip = Get-NetIPAddress -AddressFamily IPv4 -ErrorAction SilentlyContinue |
  Where-Object { $_.IPAddress -notlike '127.*' -and $_.IPAddress -notlike '169.254.*' -and $_.InterfaceAlias -notmatch 'vEthernet|WSL|Hyper-V|Loopback|VPN|Docker' -and $_.PrefixOrigin -ne 'WellKnown' } |
  Sort-Object -Property InterfaceMetric | Select-Object -First 1 -ExpandProperty IPAddress
if (-not $ip) { throw 'No encontré la IP de tu red local. Conéctate a Wi-Fi/Ethernet.' }
Write-Host "IP de esta PC: $ip"

$kv = @{}
supabase status -o env 2>$null | ForEach-Object { if ($_ -match '^([A-Z_]+)="?(.*?)"?$') { $kv[$Matches[1]] = $Matches[2] } }
if (-not $kv['ANON_KEY']) { throw 'Supabase local no está arriba. Ejecuta: supabase start' }

dotnet publish src/Upark.Web -c Release -o publish/web | Out-Null
# La web usa el MISMO origen para la API: DevHost reenvía /auth, /rest, /realtime y /functions a Supabase local.
python -I scripts/finalize-web.py --dir publish/web/wwwroot --url "https://${ip}:$Puerto" --anon-key $kv['ANON_KEY']

Write-Host ''
Write-Host 'En el iPhone (misma Wi-Fi):'
Write-Host "  1) Safari: https://${ip}:$Puerto/dev-ca.crt  -> Permitir -> Ajustes > Perfil descargado > Instalar"
Write-Host '  2) Ajustes > General > Información > Ajustes de confianza de certificados > activa "uPark Dev CA"'
Write-Host "  3) Safari: https://${ip}:$Puerto  (si Windows pregunta por el firewall, permite redes privadas)"
dotnet run --project tools/Upark.DevHost -c Release -- --web (Join-Path (Get-Location) 'publish/web/wwwroot') --supabase $kv['API_URL'] --port $Puerto
