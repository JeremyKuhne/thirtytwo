param(
    [ValidateSet('Debug', 'Release')]
    [string] $Configuration = 'Release'
)

$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path $PSScriptRoot -Parent
$artifacts = Join-Path $repoRoot "artifacts/package-tests/$([Guid]::NewGuid().ToString('N'))"
$packages = Join-Path $artifacts 'packages'
$restoreRoot = Join-Path $artifacts 'restore'
$nugetConfig = Join-Path $artifacts 'NuGet.Config'
$version = '0.0.0-local'

New-Item -ItemType Directory -Force -Path $packages, $restoreRoot | Out-Null

$writerSettings = [System.Xml.XmlWriterSettings]::new()
$writerSettings.Indent = $true
$writer = [System.Xml.XmlWriter]::Create($nugetConfig, $writerSettings)
try {
    $writer.WriteStartDocument()
    $writer.WriteStartElement('configuration')
    $writer.WriteStartElement('packageSources')
    $writer.WriteStartElement('clear')
    $writer.WriteEndElement()
    foreach ($source in @(
        @{ Key = 'local'; Value = $packages },
        @{ Key = 'nuget'; Value = 'https://api.nuget.org/v3/index.json' },
        @{ Key = 'winsdk'; Value = 'https://pkgs.dev.azure.com/azure-public/winsdk/_packaging/CI/nuget/v3/index.json' }
    )) {
        $writer.WriteStartElement('add')
        $writer.WriteAttributeString('key', $source.Key)
        $writer.WriteAttributeString('value', $source.Value)
        $writer.WriteEndElement()
    }

    $writer.WriteEndElement()
    $writer.WriteEndElement()
    $writer.WriteEndDocument()
}
finally {
    $writer.Dispose()
}

dotnet pack (Join-Path $repoRoot 'src/thirtytwo/thirtytwo.csproj') `
    --configuration $Configuration `
    --output $packages `
    -p:Version=$version
if ($LASTEXITCODE -ne 0) { throw 'Packing thirtytwo failed.' }

dotnet pack (Join-Path $repoRoot 'src/thirtytwo.winui/thirtytwo.winui.csproj') `
    --configuration $Configuration `
    --output $packages `
    -p:Version=$version
if ($LASTEXITCODE -ne 0) { throw 'Packing thirtytwo.winui failed.' }

function Restore-And-ReadAssets([string] $ProjectName) {
    $projectDirectory = Join-Path $repoRoot "src/package-tests/$ProjectName"
    $project = Join-Path $projectDirectory "$ProjectName.csproj"
    $packageRoot = Join-Path $restoreRoot $ProjectName
    $intermediateRoot = Join-Path $artifacts "obj/$ProjectName/"
    $outputRoot = Join-Path $artifacts "bin/$ProjectName/"

    dotnet restore $project `
        --disable-build-servers `
        --packages $packageRoot `
        --configfile $nugetConfig `
        -p:BaseIntermediateOutputPath=$intermediateRoot `
        -p:BaseOutputPath=$outputRoot `
        --force-evaluate | Out-Host
    if ($LASTEXITCODE -ne 0) { throw "Restoring $ProjectName failed." }

    dotnet build $project `
        --configuration $Configuration `
        --disable-build-servers `
        --no-restore `
        -p:BaseIntermediateOutputPath=$intermediateRoot `
        -p:BaseOutputPath=$outputRoot | Out-Host
    if ($LASTEXITCODE -ne 0) { throw "Building $ProjectName failed." }

    return Get-Content (Join-Path $intermediateRoot 'project.assets.json') -Raw | ConvertFrom-Json
}

function Assert-FrameworkAssets($Assets, [string] $PackageName, [string[]] $ExpectedFrameworks) {
    $frameworks = $Assets.targets.PSObject.Properties.Name
    foreach ($expected in $ExpectedFrameworks) {
        if ($expected -notin $frameworks) {
            throw "Expected $PackageName to be restored for '$expected'."
        }
    }

    foreach ($target in $Assets.targets.PSObject.Properties) {
        $library = $target.Value."$PackageName/$version"
        # NuGet writes the default Windows version and trims a zero revision from explicit versions.
        $framework = $target.Name -replace '-windows$', '-windows7.0' -replace '(-windows\d+\.\d+\.\d+)\.0$', '$1'
        $expectedAsset = "lib/$framework/$PackageName.dll"
        if ($null -eq $library.compile -or $null -eq $library.compile.PSObject.Properties[$expectedAsset]) {
            throw "$PackageName did not supply '$expectedAsset' to the consumer."
        }
    }
}

$coreAssets = Restore-And-ReadAssets 'CoreOnlyConsumer'
Assert-FrameworkAssets $coreAssets 'thirtytwo' @('net10.0-windows', 'net11.0-windows')
$coreLibraries = @($coreAssets.libraries.PSObject.Properties.Name)
if ($coreLibraries -match '^Microsoft\.WindowsAppSDK(?:\.|/)') {
    throw 'The core-only consumer restored a Microsoft.WindowsAppSDK package.'
}

if ($coreLibraries -match '^thirtytwo\.winui/') {
    throw 'The core-only consumer restored thirtytwo.winui.'
}

$winuiAssets = Restore-And-ReadAssets 'WinUIConsumer'
Assert-FrameworkAssets $winuiAssets 'thirtytwo.winui' @('net10.0-windows10.0.17763.0', 'net11.0-windows10.0.17763.0')
$winuiLibraries = @($winuiAssets.libraries.PSObject.Properties.Name)
if ($winuiLibraries -notcontains "thirtytwo/$version") {
    throw 'The WinUI consumer did not restore the local thirtytwo package.'
}

if ($winuiLibraries -notcontains "thirtytwo.winui/$version") {
    throw 'The WinUI consumer did not restore the local thirtytwo.winui package.'
}

$packageVersions = [xml](Get-Content (Join-Path $repoRoot 'Directory.Packages.props') -Raw)
$appSdkVersion = $packageVersions.SelectSingleNode("//PackageVersion[@Include='Microsoft.WindowsAppSDK']").Version
$expectedAppSdk = "Microsoft.WindowsAppSDK/$appSdkVersion"
foreach ($target in $winuiAssets.targets.PSObject.Properties) {
    if ($null -eq $target.Value.PSObject.Properties[$expectedAppSdk]) {
        throw "Expected $expectedAppSdk for '$($target.Name)'."
    }
}

foreach ($framework in $winuiAssets.project.frameworks.PSObject.Properties.Value.targetAlias) {
    $deploymentProperties = dotnet msbuild `
        (Join-Path $repoRoot 'src/thirtytwo.winui/thirtytwo.winui.csproj') `
        "-p:TargetFramework=$framework" `
        -getProperty:WindowsPackageType `
        -getProperty:WindowsAppSDKSelfContained `
        -getProperty:SelfContained `
        -getProperty:RuntimeIdentifier
    if ($LASTEXITCODE -ne 0) { throw "Evaluating thirtytwo.winui for '$framework' failed." }

    $deploymentProperties = $deploymentProperties | ConvertFrom-Json
    foreach ($propertyName in @('WindowsPackageType', 'WindowsAppSDKSelfContained', 'SelfContained', 'RuntimeIdentifier')) {
        if ($deploymentProperties.Properties.$propertyName) {
            throw "thirtytwo.winui forces $propertyName='$($deploymentProperties.Properties.$propertyName)' for '$framework'."
        }
    }
}

Remove-Item -LiteralPath $artifacts -Recurse -Force
Write-Host 'WinUI package isolation checks passed.'