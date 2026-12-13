$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
New-Item -ItemType Directory -Force build | Out-Null
function Get-BuildPackage($Name, $Version, $Hash, $Folder) {
    $archive = "build/$Folder.zip"
    if (!(Test-Path $archive)) {
        Invoke-WebRequest "https://api.nuget.org/v3-flatcontainer/$Name/$Version/$Name.$Version.nupkg" -OutFile $archive -UseBasicParsing
    }
    if ((Get-FileHash $archive).Hash -ne $Hash) { throw "Invalid package hash for $Name" }
    Expand-Archive $archive "build/$Folder" -Force
}
Get-BuildPackage microsoft.net.compilers.toolset 4.14.0 941A9CF3EA618D88D01A3DD6B1A45A06BCF07716A9F81CE4031CAA3EDD24A845 compiler
Get-BuildPackage microsoft.netframework.referenceassemblies.net48 1.0.3 8A7E348538E7EB91351696911689F49E3D4F63F8BAB517432BBE159B8B1104A2 refs
$csc = 'build/compiler/tasks/net472/csc.exe'
$refs = 'build/refs/build/.NETFramework/v4.8'
$options = @('/nologo','/noconfig','/nostdlib','/deterministic','/platform:x64','/unsafe','/optimize+','/warnaserror',
    "/reference:$refs/mscorlib.dll","/reference:$refs/System.dll","/reference:$refs/System.Core.dll")
& $csc @options /out:build/BDXMarketReader.exe Program.cs Trace.cs Wallet.cs
if ($LASTEXITCODE) { throw 'Build failed' }
& $csc @options /out:build/Tests.exe Tests.cs Trace.cs Wallet.cs
if ($LASTEXITCODE) { throw 'Test compilation failed' }
& ./build/Tests.exe
if ($LASTEXITCODE) { throw 'Tests failed' }
(Get-FileHash build/BDXMarketReader.exe).Hash + '  BDXMarketReader.exe' | Set-Content build/SHA256SUMS -Encoding ascii
Get-Content build/SHA256SUMS
