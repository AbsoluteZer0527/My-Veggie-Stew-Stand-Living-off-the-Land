# Run from any directory with the .NET 10 SDK. No Unity editor or external packages required.
$ErrorActionPreference = 'Stop'
$storyWorkspace = Split-Path $PSScriptRoot -Parent
$storyChecksDir = Join-Path $storyWorkspace 'Temp/GoatStoryChecks'
New-Item -ItemType Directory -Force -Path $storyChecksDir | Out-Null
$storySource = [System.Security.SecurityElement]::Escape((Join-Path $storyWorkspace 'Assets/Scripts/Core/GoatStoryProgress.cs'))
$checksSource = [System.Security.SecurityElement]::Escape((Join-Path $PSScriptRoot 'GoatStoryChecks.cs'))
$geometrySource = [System.Security.SecurityElement]::Escape((Join-Path $storyWorkspace 'Assets/Scripts/Forest/ForestSpawnGeometry.cs'))
$geometryChecks = [System.Security.SecurityElement]::Escape((Join-Path $PSScriptRoot 'ForestSpawnGeometryChecks.cs'))
$storyProject = Join-Path $storyChecksDir 'GoatStoryChecks.csproj'
@"
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>Exe</OutputType>
    <TargetFramework>net10.0</TargetFramework>
    <EnableDefaultCompileItems>false</EnableDefaultCompileItems>
  </PropertyGroup>
  <ItemGroup>
    <Compile Include="$storySource" />
    <Compile Include="$checksSource" />
    <Compile Include="$geometrySource" />
    <Compile Include="$geometryChecks" />
  </ItemGroup>
</Project>
"@ | Set-Content -LiteralPath $storyProject
$storyNuGetConfig = Join-Path $storyChecksDir 'NuGet.Config'
'<configuration><packageSources><clear /></packageSources></configuration>' | Set-Content -LiteralPath $storyNuGetConfig
dotnet restore $storyProject --configfile $storyNuGetConfig --verbosity quiet
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
dotnet run --project $storyProject --no-restore --verbosity quiet
exit $LASTEXITCODE
