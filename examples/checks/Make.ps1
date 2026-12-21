#requires -Version 7.0
param(
    [Parameter(Mandatory)][string]$OutputFolder,
    [ValidateRange(1,2147483647)][int]$HeightMm=1000,
    [ValidateRange(1,2147483647)][int]$Version=1
)
$ErrorActionPreference='Stop'
$folder=[IO.Path]::GetFullPath($OutputFolder)
if((Test-Path -LiteralPath $folder) -or -not (Test-Path -LiteralPath (Split-Path -Parent $folder) -PathType Container)){
    throw 'Select a new output folder in an existing work area.'
}
$null=New-Item -ItemType Directory -Path $folder
$work=Join-Path $folder 'Build'
$null=New-Item -ItemType Directory -Path $work
$feed=Join-Path $folder 'Empty'
$null=New-Item -ItemType Directory -Path $feed
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'HeightCheck.cs') -Destination $work
$project=Join-Path $work 'HeightCheck.csproj'
$body=@'
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net10.0</TargetFramework>
    <OutputType>Exe</OutputType>
    <UseAppHost>false</UseAppHost>
    <Nullable>enable</Nullable>
    <NuGetAudit>false</NuGetAudit>
  </PropertyGroup>
</Project>
'@
[IO.File]::WriteAllText($project,$body)
$before=$env:DOTNET_CLI_TELEMETRY_OPTOUT
try{
    $env:DOTNET_CLI_TELEMETRY_OPTOUT='1'
    dotnet restore $project --source $feed --disable-parallel -v:q
    if($LASTEXITCODE){throw 'The .NET 10 SDK and local targeting pack are required.'}
    dotnet build $project -c Release -m:1 --no-restore -v:q
    if($LASTEXITCODE){throw 'Build failed.'}
    $program=Join-Path $work 'bin/Release/net10.0/HeightCheck.dll'
    $package=Join-Path $folder 'Height.sjcheck'
    dotnet $program build $package $HeightMm $Version
    if($LASTEXITCODE){throw 'Failed to create the example.'}
    foreach($value in 'unknown',$HeightMm){
        dotnet $program simulate $package $value
        if($LASTEXITCODE){throw 'Local simulation failed.'}
    }
    Get-FileHash -LiteralPath $package -Algorithm SHA256
}finally{$env:DOTNET_CLI_TELEMETRY_OPTOUT=$before}
