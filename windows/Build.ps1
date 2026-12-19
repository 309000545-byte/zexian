param(
    [switch]$TestBuild,
    [string]$OutDir=(Join-Path $PSScriptRoot 'bin')
)
$ErrorActionPreference='Stop'
[Console]::OutputEncoding=[System.Text.Encoding]::UTF8
$null=New-Item -ItemType Directory -Force -Path $OutDir
$out=(Resolve-Path -LiteralPath $OutDir).Path
$framework=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
if(!(Test-Path -LiteralPath (Join-Path $framework 'csc.exe'))) { $framework=Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319' }
$compiler=Join-Path $framework 'csc.exe'
Push-Location -LiteralPath $PSScriptRoot
try {
    if(!(Test-Path -LiteralPath '.\logo.ico')) { & '.\MakeIcon.ps1' }
    $expected='9172f0758ed76963e0ede3b5ca9a1fb5b82f64c7e7a92cb3a6de39efa933a668'
    if((Get-FileHash -LiteralPath '.\lib\YamlDotNet.dll' -Algorithm SHA256).Hash -ne $expected) { throw 'Unexpected YamlDotNet assembly. Use the bundled net47 version 16.3.0.' }
    $core=Join-Path $PSScriptRoot 'lib\mihomo.zip'
    if((Get-FileHash -LiteralPath $core -Algorithm SHA256).Hash -ne 'ef7dd4dfd66a3c0f89325b6a69a946ca0962f5419c2e35df70d64647cde5dc6a') {throw 'Mihomo archive checksum mismatch.'}
    if((Get-FileHash -LiteralPath '.\lib\geosite.mrs' -Algorithm SHA256).Hash -ne '0b8c7c4d9773471991dd65737fdb16f3bf1baf2512c8b764d4c235318f01b7c6') {throw 'China data checksum mismatch.'}
    if((Get-FileHash -LiteralPath '.\lib\geoip.mrs' -Algorithm SHA256).Hash -ne 'aa4ca144d92cb78fe57d5dec51a18968e09513cbd56e525cb994808ab272eab7') {throw 'China data checksum mismatch.'}
    $options=@('/nologo','/codepage:65001','/utf8output','/platform:anycpu','/optimize+','/warn:4','/win32manifest:App.manifest','/win32icon:logo.ico')
    if($TestBuild){
        $name='ZexianSolo.Tests.exe'
        $options+=@('/target:exe','/define:QA','/main:Zexian.Tests')
    }else{
        $name='ZexianSolo.exe'
        $options+=@('/target:winexe','/main:Zexian.Program')
    }
    $options+='/out:'+(Join-Path $out $name)
    foreach($assembly in @('System','System.Core','System.IO.Compression','System.IO.Compression.FileSystem','System.Drawing','System.Security','System.Web.Extensions','System.Windows.Forms','System.Xaml','System.Xml')){ $options+='/r:'+$assembly+'.dll' }
    foreach($assembly in @('WindowsBase','PresentationCore','PresentationFramework')){ $options+='/r:'+(Join-Path $framework ('WPF\'+$assembly+'.dll')) }
    $options+=@('/r:lib\YamlDotNet.dll','/resource:lib\YamlDotNet.dll,Zexian.YamlDotNet.dll','/resource:lib\YamlDotNet.LICENSE.txt,Zexian.YamlDotNet.LICENSE.txt','/resource:lib\mihomo.zip,Zexian.mihomo.zip','/resource:lib\Mihomo.LICENSE.txt,Zexian.Mihomo.LICENSE.txt','/resource:lib\geosite.mrs,Zexian.geosite.mrs','/resource:lib\geoip.mrs,Zexian.geoip.mrs','/resource:Main.xaml,Zexian.Main.xaml','/resource:logo.ico,Zexian.logo.ico')
    $options+=@('Program.cs','Regions.cs','Transport.cs','Verifier.cs','Subscription.cs','Links.cs','Engine.cs','WindowsProxy.cs','Coordinator.cs','Dashboard.cs')
    if($TestBuild){$options+='Tests.cs'}
    & $compiler @options
    if($LASTEXITCODE -ne 0) { throw 'Compilation failed.' }
    Get-Item -LiteralPath (Join-Path $out $name) | Select-Object FullName,Length
} finally { Pop-Location }
