# Restore the two upstream binaries used by Build.ps1. Run in Windows PowerShell 5.1 or PowerShell 7.
$ErrorActionPreference = 'Stop'
[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
Add-Type -AssemblyName System.IO.Compression.FileSystem
$lib = Join-Path $PSScriptRoot 'lib'
$null = New-Item -ItemType Directory -Force -Path $lib
function Save-ZexianPackage([string]$Uri,[string]$Target,[string]$Expected,[string]$Entry) {
    if(Test-Path -LiteralPath $Target) {
        if ((Get-FileHash -LiteralPath $Target -Algorithm SHA256).Hash -eq $Expected) {return}
        throw "Unexpected existing dependency at $Target"
    }
    $download = Join-Path $lib ([Guid]::NewGuid().ToString('N')+'.tmp')
    $temp = "$download.verified"
    try {
        $client = New-Object Net.WebClient
        try {
            $client.Headers.Add('User-Agent','Zexian-Build')
            $client.DownloadFile($Uri,$download)
        } finally {$client.Dispose()}
        if($Entry) {
            $archive = [IO.Compression.ZipFile]::OpenRead($download)
            try {
                $item=$archive.GetEntry($Entry)
                if(!$item){throw 'Missing expected assembly.'}
                [IO.Compression.ZipFileExtensions]::ExtractToFile($item,$temp)
            } finally {$archive.Dispose()}
        } else { Move-Item -LiteralPath $download -Destination $temp }
        if((Get-FileHash -LiteralPath $temp -Algorithm SHA256).Hash -ne $Expected){throw 'Checksum verification failed.'}
        Move-Item -LiteralPath $temp -Destination $Target
    } finally {
        if(Test-Path -LiteralPath $download){Remove-Item -LiteralPath $download -Force}
        if(Test-Path -LiteralPath $temp){Remove-Item -LiteralPath $temp -Force}
    }
}
Save-ZexianPackage 'https://api.nuget.org/v3-flatcontainer/yamldotnet/16.3.0/yamldotnet.16.3.0.nupkg' (Join-Path $lib 'YamlDotNet.dll') '9172f0758ed76963e0ede3b5ca9a1fb5b82f64c7e7a92cb3a6de39efa933a668' 'lib/net47/YamlDotNet.dll'
Save-ZexianPackage 'https://github.com/MetaCubeX/mihomo/releases/download/v1.19.35/mihomo-windows-amd64-compatible-v1.19.35.zip' (Join-Path $lib 'mihomo.zip') 'ef7dd4dfd66a3c0f89325b6a69a946ca0962f5419c2e35df70d64647cde5dc6a' ''
Write-Output 'Verified all Windows dependencies.'
