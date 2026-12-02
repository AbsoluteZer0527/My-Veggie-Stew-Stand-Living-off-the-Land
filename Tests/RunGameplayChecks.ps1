# .NET 10 SDK, no Unity editor or external packages needed. Output stays in ignored Temp/.
$ErrorActionPreference = 'Stop'
$gameplayWorkspace = Split-Path $PSScriptRoot -Parent
$gameplayOutput = Join-Path $gameplayWorkspace 'Temp/GameplayChecks'
New-Item -ItemType Directory -Force -Path $gameplayOutput | Out-Null
$gameplaySources = @(
    'Tests/GameplayChecks.cs'
    'Tests/NpcOrderChecks.cs'
    'Tests/UnityGameplayStubs.cs'
    'Assets/Scripts/Editor/GameBalanceChecks.cs'
    'Assets/Scripts/Core/GameManager.cs'
    'Assets/Scripts/Core/GoatStoryProgress.cs'
    'Assets/Scripts/Core/Difficulty.cs'
    'Assets/Scripts/Core/Upgrades.cs'
    'Assets/Scripts/Core/SceneDoor.cs'
    'Assets/Scripts/Kitchen/KitchenDialogueData.cs'
    'Assets/Scripts/Kitchen/KitchenDialogue.cs'
    'Assets/Scripts/Kitchen/DialogueLine.cs'
    'Assets/Scripts/Kitchen/IngredientData.cs'
) | ForEach-Object {
    $gameplaySource = [System.Security.SecurityElement]::Escape((Join-Path $gameplayWorkspace $_))
    "    <Compile Include=`"$gameplaySource`" />"
}
$gameplayProject = Join-Path $gameplayOutput 'GameplayChecks.csproj'
@"
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>Exe</OutputType>
    <TargetFramework>net10.0</TargetFramework>
    <EnableDefaultCompileItems>false</EnableDefaultCompileItems>
  </PropertyGroup>
  <ItemGroup>
$($gameplaySources -join [Environment]::NewLine)
  </ItemGroup>
</Project>
"@ | Set-Content -LiteralPath $gameplayProject
$gameplayNuGetConfig = Join-Path $gameplayOutput 'NuGet.Config'
'<configuration><packageSources><clear /></packageSources></configuration>' | Set-Content -LiteralPath $gameplayNuGetConfig
dotnet restore $gameplayProject --configfile $gameplayNuGetConfig --verbosity quiet
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
dotnet run --project $gameplayProject --no-restore --verbosity quiet -- $gameplayWorkspace
exit $LASTEXITCODE
