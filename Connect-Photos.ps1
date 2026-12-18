$ErrorActionPreference = 'Stop'

$appDirectory = Join-Path $PSScriptRoot 'Fashion.App'
$dataDirectory = Join-Path $appDirectory 'Data'
$imagesDirectory = Join-Path $dataDirectory 'Images'
$catalogPath = Join-Path $dataDirectory 'products.json'
[object[]]$products = Get-Content -LiteralPath $catalogPath -Raw -Encoding UTF8 | ConvertFrom-Json
$extensions = @('.jpg', '.png', '.webp', '.jpeg')

$photos = @{}
foreach ($file in Get-ChildItem -LiteralPath $imagesDirectory -File | Sort-Object Name) {
    $extension = $file.Extension.ToLowerInvariant()
    if ($file.Length -eq 0 -or $extension -notin $extensions) { continue }
    if (-not $photos.ContainsKey($file.BaseName)) { $photos[$file.BaseName] = @{} }
    if (-not $photos[$file.BaseName].ContainsKey($extension)) {
        $photos[$file.BaseName][$extension] = $file
    }
}

$matchedFiles = @()
$changed = $false
foreach ($product in $products) {
    if (-not $photos.ContainsKey($product.id)) { continue }
    $formats = $photos[$product.id]
    $available = @($extensions | Where-Object { $formats.ContainsKey($_) })
    $file = $formats[$available[0]]
    if ($available.Count -gt 1) {
        Write-Warning "Multiple photos for $($product.id). Using $($file.Name)."
    }
    $relativePath = "Images/$($file.Name)"
    if ($product.imagePath -cne $relativePath) {
        if ($null -eq $product.PSObject.Properties['imagePath']) {
            $product | Add-Member -NotePropertyName 'imagePath' -NotePropertyValue $relativePath
        } else {
            $product.imagePath = $relativePath
        }
        $changed = $true
    }
    $matchedFiles += $file
}

if ($matchedFiles.Count -eq 0) {
    Write-Output 'No photos matching a product ID were found. Catalog unchanged.'
    return
}

if ($changed) {
    $temporaryPath = Join-Path $dataDirectory ([IO.Path]::GetRandomFileName())
    try {
        $json = ConvertTo-Json -InputObject $products -Depth 30
        [IO.File]::WriteAllText($temporaryPath, $json + [Environment]::NewLine, [Text.UTF8Encoding]::new($false))
        [IO.File]::Replace($temporaryPath, $catalogPath, [NullString]::Value)
    } finally {
        if (Test-Path -LiteralPath $temporaryPath) { Remove-Item -LiteralPath $temporaryPath }
    }
}

# Refresh standard local builds so the existing executable can be restarted directly.
foreach ($configuration in @('Debug', 'Release')) {
    $output = Join-Path $appDirectory "bin/$configuration/net10.0"
    if (-not (Test-Path -LiteralPath (Join-Path $output 'Fashion.App.dll') -PathType Leaf)) { continue }
    $outputImages = Join-Path $output 'Data/Images'
    [void][IO.Directory]::CreateDirectory($outputImages)
    foreach ($file in $matchedFiles) {
        Copy-Item -LiteralPath $file.FullName -Destination $outputImages -Force
    }
    Copy-Item -LiteralPath $catalogPath -Destination (Join-Path $output 'Data/products.json') -Force
}

Write-Output "Photos connected: $($matchedFiles.Count). Restart FORMA to see them."
