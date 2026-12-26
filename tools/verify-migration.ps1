param(
    [string]$GameDir = "C:\Games\Steam\steamapps\common\Dyson Sphere Program",
    [string]$Artifact = "",
    [switch]$SkipTests
)

# 离线迁移守卫：不启动游戏、不写游戏目录，只读编译产物/仓库并运行纯托管编解码测试。
$ErrorActionPreference = "Stop"
$root = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path
if ([string]::IsNullOrWhiteSpace($Artifact)) { $Artifact = Join-Path $root "bin\Release\DSP-MolecularHub.dll" }
$Artifact = (Resolve-Path $Artifact).Path
$script:passed = 0

function Assert([bool]$Condition, [string]$Message) {
    if (-not $Condition) { throw "VERIFY FAILED: $Message" }
    $script:passed++
    Write-Output "[ok] $Message"
}

Write-Output "Repository: $root"
Write-Output "Artifact  : $Artifact"

# 1) 官方 DSPCore 0.3.0 开发引用固定哈希，且不作为运行时依赖随包输出。
$expectedHash = "6C438A3042DDC9305547763DA9E377075DAE1778BCDDBA18CB132896E8CF906E"
$refDll = Join-Path $root "refs\DSPCore.dll"
$refHash = (Get-FileHash -LiteralPath $refDll -Algorithm SHA256).Hash
Assert ($refHash -eq $expectedHash) "refs/DSPCore.dll SHA256 matches official DSPCore 0.3.0 ($refHash)"
Assert ((Get-Item -LiteralPath $refDll).Length -eq 1835520) "refs/DSPCore.dll size is 1835520 bytes"
$outDir = Split-Path $Artifact -Parent
Assert (-not (Test-Path -LiteralPath (Join-Path $outDir "DSPCore.dll"))) "DSPCore.dll is not copied to the build output (Private=false)"
Assert (-not (Test-Path -LiteralPath (Join-Path $outDir "DSPCore.pdb"))) "DSPCore PDB is not copied to the build output"

# 2) Manifest / csproj 依赖与版本。
$manifest = Get-Content -LiteralPath (Join-Path $root "manifest.json") -Raw -Encoding UTF8 | ConvertFrom-Json
Assert ($manifest.version_number -eq "0.3.0") "manifest version_number is 0.3.0"
$deps = @($manifest.dependencies)
Assert ($deps.Count -eq 2 -and $deps -contains "xiaoye97-BepInEx-5.4.17" -and $deps -contains "DSPModding-DSPCore-0.3.0") "manifest dependencies are exactly BepInEx 5.4.17 + DSPCore 0.3.0"
Assert (($deps -join ";") -notmatch "CommonAPI|LDBTool|HarmonyX") "manifest has no CommonAPI/LDBTool/HarmonyX dependencies"

[xml]$proj = Get-Content -LiteralPath (Join-Path $root "DSP-MolecularHub.csproj") -Raw -Encoding UTF8
$pkgRefs = @($proj.SelectNodes("//*[local-name()='PackageReference']") | ForEach-Object { $_.Include })
foreach ($banned in @("CommonAPI", "LDBTool", "HarmonyX", "BepInEx.Core")) {
    Assert (-not ($pkgRefs -contains $banned)) "csproj has no $banned PackageReference"
}
Assert ($pkgRefs -contains "DysonSphereProgram.GameLibs" -and $pkgRefs -contains "BepInEx.Analyzers") "csproj keeps offline GameLibs/analyzer packages"
$dspRef = @($proj.SelectNodes("//*[local-name()='Reference']") | Where-Object { $_.Include -eq "DSPCore" })
Assert ($dspRef.Count -eq 1 -and $dspRef[0].HintPath -eq '$(MSBuildThisFileDirectory)refs\DSPCore.dll' -and $dspRef[0].Private -eq "false") "csproj DSPCore reference is dev-only refs/DSPCore.dll with Private=false"
$directRefs = @($proj.SelectNodes("//*[local-name()='Reference']") | ForEach-Object { $_.Include })
Assert (@($directRefs | Where-Object { $_ -match "CommonAPI|LDBTool|HarmonyX" }).Count -eq 0) "csproj has no old-framework direct references"
Assert (@($directRefs | Where-Object { $_ -eq "BepInEx" }).Count -eq 1 -and @($directRefs | Where-Object { $_ -eq "0Harmony" }).Count -eq 1) "csproj directly references BepInEx/0Harmony runtime assemblies"

# 3) 源码接线守卫（只看真实代码，不把迁移注释当引用）。
$sourceFiles = Get-ChildItem -LiteralPath $root -Recurse -File -Filter *.cs | Where-Object { $_.FullName -notmatch '\\(bin|obj|refs|tests|tools)\\' }
Assert ($sourceFiles.Count -gt 10) "found $($sourceFiles.Count) source files"
$forbidden = @()
foreach ($file in $sourceFiles) {
    $text = Get-Content -LiteralPath $file.FullName -Raw -Encoding UTF8
    if ($text -match '(?m)^\s*using\s+(CommonAPI|DSPCore\.Systems|LDBTool)\b') { $forbidden += "$($file.Name): old using" }
    if ($text -match '(?m)^\s*using\s+.*\.ModLocalization\b') { $forbidden += "$($file.Name): old localization using" }
    if ($text -match '\bCommonAPISubmoduleDependency\b|\bProtoRegistry\s*\.|\bLocalizationModule\s*\.') { $forbidden += "$($file.Name): old framework call" }
    if ($text -match '\bMHUBTRL1\b|HubSaveStore|EntityCustom|CompatProbe|HotTune\.Poll') { $forbidden += "$($file.Name): legacy save/config shim" }
}
Assert ($forbidden.Count -eq 0) ("source contains no old-framework calls/shims" + $(if ($forbidden.Count) { ": " + ($forbidden -join "; ") }))
Assert (-not (Test-Path -LiteralPath (Join-Path $root "Save\HubSaveStore.cs"))) "legacy .dsv trailer store is removed"
Assert (-not (Test-Path -LiteralPath (Join-Path $root "Common\CompatProbe.cs"))) "legacy CommonAPI compatibility probe is removed"
Assert (-not (Test-Path -LiteralPath (Join-Path $root "Common\EntityCustom.cs"))) "legacy EntityCustom shim is removed"
$pluginSrc = Get-Content -LiteralPath (Join-Path $root "Plugin.cs") -Raw -Encoding UTF8
foreach ($needle in @(
    "[BepInDependency(DSPCorePlugin.PluginGuid)]",
    "DspCore.Bind(this)",
    "Mod.Data(RegisterContent, o => o.Purpose =",
    "Mod.DataPostLoad(OnLoadingFinished, o => o.Purpose =",
    "Mod.RegisterComponentForItem<HubComponent>(HubConst.ComponentKey, HubConst.StableItemKey)",
    "Mod.Patch(HubConst.GUID",
    "p => p.Description =",
    "Mod.RegisterTab(HubConst.TabId, ""molecularHubName"", HubConst.VanillaMk4Icon)",
    "new ProtoStableId(HubConst.StableItemKey, HubConst.ItemId)",
    "new ProtoStableId(HubConst.StableRecipeKey, HubConst.RecipeId)",
    "seconds: 4.0",
    "new ProtoStableId(HubConst.StableTechKey, HubConst.TechId)",
    "ctx.TryGetItem(HubConst.RuntimeItemId, out hubItem)"
)) {
    Assert ($pluginSrc.Contains($needle)) "Plugin.cs wires $needle"
}
Assert ($pluginSrc -notmatch 'Mod\.ComponentForItem|Icons\.FromResources|timeSpend:\s*240|AsTechnology\(|\.Build\(\)') "Plugin.cs contains no retired DSPCore 0.2.0 authoring calls"
Assert ($pluginSrc -notmatch '(?m)^\s*private\s+void\s+Update\s*\(') "Plugin has no BaseUnityPlugin.Update tick"
$configSrc = Get-Content -LiteralPath (Join-Path $root "Common\ModConfig.cs") -Raw -Encoding UTF8
Assert ($configSrc -match "OptionsSection\(" -and $configSrc -match "BindBool\(" -and $configSrc -match "BindInt\(" -and $configSrc -match "\.ShowInSettings\(\)" -and $configSrc -match "\.OnChanged\(OnDebugChanged\)") "ModConfig binds DSPCore 0.3.0 OptionsSection entries and subscribes OnChanged"
Assert ($configSrc -notmatch "ForSettingsPage|\.Changed\s*\+=") "ModConfig uses no retired settings/change API"
$textSrc = Get-Content -LiteralPath (Join-Path $root "Common\HubText.cs") -Raw -Encoding UTF8
Assert ($textSrc -match "mod\.Localization\.SetText\(" -and $textSrc -notmatch '\bmod\.Text\(') "HubText registers translations through mod.Localization.SetText"
$hubSrc = Get-Content -LiteralPath (Join-Path $root "Core\HubComponent.cs") -Raw -Encoding UTF8
Assert ($hubSrc -match "partial class HubComponent\s*:\s*DSPCore\.CoreFactoryComponent") "HubComponent derives from DSPCore.CoreFactoryComponent"
$blueprintSrc = Get-Content -LiteralPath (Join-Path $root "Core\HubCopyPaste.cs") -Raw -Encoding UTF8
Assert ($blueprintSrc -match "mod\.RegisterBlueprint\(" -and $blueprintSrc -match "options\.CanPaste" -and $blueprintSrc -match "options\.ApplyPrebuild" -and $blueprintSrc -match "options\.RemapIds" -and $blueprintSrc -notmatch "BuildingParameterDescriptor|DspCore\.Blueprints\.Register") "HubCopyPaste uses DSPCore.RegisterBlueprint instead of legacy clipboard hooks"
Assert (Test-Path -LiteralPath (Join-Path $root "UI\HubUiCompat.cs")) "Hub UI compatibility adapters for DSPCore 0.3.0 are present"

# 4) IL 元数据检查：依赖、绑定特性、组件基类、DSPCore API 使用。
$cecilPath = Join-Path $GameDir "BepInEx\core\Mono.Cecil.dll"
Add-Type -Path $cecilPath
$asm = [Mono.Cecil.AssemblyDefinition]::ReadAssembly($Artifact)
Assert ($asm.Name.Name -eq "DSP-MolecularHub" -and $asm.Name.Version.ToString() -eq "0.3.0.0") "artifact identity/version is DSP-MolecularHub 0.3.0.0"
$refsByName = @{}
foreach ($r in $asm.MainModule.AssemblyReferences) { $refsByName[$r.Name] = $r.Version.ToString() }
Assert ($refsByName.ContainsKey("DSPCore") -and $refsByName["DSPCore"] -eq "0.3.0.0") "artifact references DSPCore 0.3.0.0"
Assert ($refsByName.ContainsKey("BepInEx") -and $refsByName["BepInEx"] -eq "5.4.17.0") "artifact references BepInEx 5.4.17.0"
Assert ($refsByName.ContainsKey("0Harmony") -and $refsByName["0Harmony"] -eq "2.5.5.0") "artifact references BepInEx-bundled 0Harmony 2.5.5.0"
$legacyRefs = @($refsByName.Keys | Where-Object { $_ -match "CommonAPI|LDBTool|HarmonyX|BepInEx\.Core" })
Assert ($legacyRefs.Count -eq 0) "no assembly reference to retired frameworks: $($legacyRefs -join ', ')"
Assert (@($asm.MainModule.Resources | Where-Object { $_.Name -match "DSPCore|CommonAPI|LDBTool" }).Count -eq 0) "artifact embeds no DSPCore/old-framework library"

$pluginType = $asm.MainModule.Types | Where-Object { $_.FullName -eq "DSPMolecularHub.Plugin" }
Assert ($null -ne $pluginType) "found DSPMolecularHub.Plugin type"
$pluginAttrs = @($pluginType.CustomAttributes)
$attrBlob = { param($name) $a = $pluginAttrs | Where-Object { $_.AttributeType.Name -eq $name }; if ($a) { [Text.Encoding]::ASCII.GetString($a.GetBlob()) } else { "" } }
$pluginBlob = & $attrBlob "BepInPlugin"
Assert ($pluginBlob.Contains("org.xcm.dsp.molecularhub") -and $pluginBlob.Contains("0.3.0")) "BepInPlugin metadata is org.xcm.dsp.molecularhub 0.3.0"
$depsAttrs = @($pluginAttrs | Where-Object { $_.AttributeType.Name -eq "BepInDependency" })
Assert ($depsAttrs.Count -eq 1) "Plugin has exactly one BepInDependency"
$depBlob = [byte[]]$depsAttrs[0].GetBlob()
$depText = [Text.Encoding]::ASCII.GetString($depBlob)
$depGuid = "org.dspmodding.dspcore"
$flagOffset = 3 + $depGuid.Length
Assert ($depText.Contains($depGuid) -and $depBlob.Length -ge $flagOffset + 4 -and [BitConverter]::ToInt32($depBlob, $flagOffset) -eq 1) "sole BepInDependency is hard dependency org.dspmodding.dspcore"
$oldAttrs = @()
foreach ($type in $asm.MainModule.GetTypes()) {
    foreach ($ca in $type.CustomAttributes) { if ($ca.AttributeType.FullName -match "CommonAPI|LDBTool|HarmonyX") { $oldAttrs += "$($type.FullName):$($ca.AttributeType.FullName)" } }
    foreach ($m in $type.Methods) { foreach ($ca in $m.CustomAttributes) { if ($ca.AttributeType.FullName -match "CommonAPI|LDBTool|HarmonyX") { $oldAttrs += "$($type.FullName)::$($m.Name):$($ca.AttributeType.FullName)" } } }
}
Assert ($oldAttrs.Count -eq 0) "artifact has no CommonAPI/LDBTool/HarmonyX attributes"

$hubType = $asm.MainModule.Types | Where-Object { $_.FullName -eq "DSPMolecularHub.HubComponent" }
Assert ($null -ne $hubType -and $hubType.BaseType.FullName -eq "DSPCore.CoreFactoryComponent") "HubComponent IL base type is DSPCore.CoreFactoryComponent"
$overrideNames = @($hubType.Methods | Where-Object { $_.IsVirtual -and -not $_.IsNewSlot -and $_.IsReuseSlot } | ForEach-Object { $_.Name })
foreach ($requiredOverride in @("Export", "Import", "OnAdded", "OnRemoved", "IntoOtherSave")) {
    Assert ($overrideNames -contains $requiredOverride) "HubComponent overrides CoreFactoryComponent.$requiredOverride"
}

$memberRefs = @($asm.MainModule.GetMemberReferences() | ForEach-Object { "$($_.DeclaringType.FullName)::$($_.Name)" } | Sort-Object -Unique)
foreach ($api in @(
    'DSPCore.DspCore::Bind',
    'DSPCore.ModExtensions::OptionsSection',
    'DSPCore.ModExtensions::Data',
    'DSPCore.ModExtensions::DataPostLoad',
    'DSPCore.GameExtensions::RegisterComponentForItem',
    'DSPCore.ModExtensions::Patch',
    'DSPCore.ModExtensions::RegisterBlueprint',
    'DSPCore.ModExtensions::RegisterTab',
    'DSPCore.Lifecycle::OnUpdate',
    'DSPCore.Lifecycle::OnDestroyed',
    'DSPCore.ProtoPhaseContext::CloneBuilding',
    'DSPCore.ProtoPhaseContext::CreateRecipe',
    'DSPCore.ProtoPhaseContext::CreateTech',
    'DSPCore.ProtoPhaseContext::TryGetItem',
    'DSPCore.OptionSection::BindBool',
    'DSPCore.OptionSection::BindInt',
    'DSPCore.OptionSection::ShowInSettings',
    'DSPCore.OptionEntry`1<System.Boolean>::OnChanged',
    'DSPCore.OptionEntry`1<System.Boolean>::ShowInSettings',
    'DSPCore.ModLocalization::SetText'
)) {
    Assert ($memberRefs -contains $api) "artifact calls $api"
}
Assert (@($memberRefs | Where-Object { $_ -match "^CommonAPI\.|^LDBTool\." }).Count -eq 0) "artifact has no calls into CommonAPI/LDBTool"
Assert (@($memberRefs | Where-Object { $_ -match "^DSPCore\.ModContext::(ComponentForItem|Patch)|^DSPCore\.Icons\." }).Count -eq 0) "artifact has no calls into retired DSPCore 0.2.0 APIs"

# 5) Pure managed codec tests (no game launch, no network).
if (-not $SkipTests) {
    $testProj = Join-Path $root "tests\HubStateCodec.Tests\HubStateCodec.Tests.csproj"
    $testOutput = & dotnet run --project $testProj -c Release --nologo 2>&1 | Out-String
    Assert ($LASTEXITCODE -eq 0 -and $testOutput -match "PASS HubStateCodec[/ ]offline checks: \d+") "offline codec tests passed: $($testOutput.Trim())"
}

$artifactInfo = Get-Item -LiteralPath $Artifact
$artifactHash = (Get-FileHash -LiteralPath $Artifact -Algorithm SHA256).Hash
Write-Output ""
Write-Output "VERIFY PASS ($($script:passed) checks)"
Write-Output "Artifact: $($artifactInfo.FullName)"
Write-Output "Size: $($artifactInfo.Length) bytes"
Write-Output "SHA256: $artifactHash"
Write-Output "AssemblyRefs: $(($refsByName.GetEnumerator() | Sort-Object Name | ForEach-Object { "$($_.Name) $($_.Value)" }) -join '; ')"
