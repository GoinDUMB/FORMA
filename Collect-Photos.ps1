# Run in Windows PowerShell with -STA for clipboard access.
$ErrorActionPreference = 'Stop'
if ([Threading.Thread]::CurrentThread.GetApartmentState() -ne 'STA') {
    throw 'Запустите скрипт через powershell.exe с параметром -STA.'
}

Add-Type -AssemblyName System.Windows.Forms, System.Drawing
if (-not ('FormaClipboard' -as [type])) {
    Add-Type -TypeDefinition @'
using System.Runtime.InteropServices;
public static class FormaClipboard
{
    [DllImport("user32.dll")]
    public static extern uint GetClipboardSequenceNumber();
}
'@
}

$dataDirectory = Join-Path $PSScriptRoot 'Fashion.App/Data'
$imagesDirectory = Join-Path $dataDirectory 'Images'
$extensions = @('.jpg', '.jpeg', '.png', '.webp')
[object[]]$products = Get-Content -LiteralPath (Join-Path $dataDirectory 'products.json') -Raw -Encoding UTF8 | ConvertFrom-Json

function Test-PhotoExists($product) {
    foreach ($extension in $extensions) {
        $file = Get-Item -LiteralPath (Join-Path $imagesDirectory ($product.id + $extension)) -ErrorAction SilentlyContinue
        if ($file -is [IO.FileInfo] -and $file.Length -gt 0) { return $true }
    }

    if (-not $product.imagePath -or [IO.Path]::IsPathRooted($product.imagePath)) { return $false }
    $linkedPath = [IO.Path]::GetFullPath((Join-Path $dataDirectory $product.imagePath))
    $imagesPrefix = [IO.Path]::GetFullPath($imagesDirectory) + [IO.Path]::DirectorySeparatorChar
    if (-not $linkedPath.StartsWith($imagesPrefix, [StringComparison]::OrdinalIgnoreCase) -or
        [IO.Path]::GetExtension($linkedPath) -notin $extensions) { return $false }
    $linkedFile = Get-Item -LiteralPath $linkedPath -ErrorAction SilentlyContinue
    return ($linkedFile -is [IO.FileInfo] -and $linkedFile.Length -gt 0)
}

function Get-ClipboardVersion {
    return [FormaClipboard]::GetClipboardSequenceNumber()
}

function Get-ClipboardBitmap {
    return [Windows.Forms.Clipboard]::GetImage()
}

function Get-ClipboardPhoto($baseline) {
    $before = Get-ClipboardVersion
    if ($before -eq 0 -or $before -eq $baseline) {
        throw 'Буфер не обновился. Скопируйте изображение и снова нажмите Enter.'
    }

    $image = Get-ClipboardBitmap
    if ($null -eq $image) { throw 'В буфере нет изображения. Скопируйте саму картинку, а не её адрес.' }
    $stream = [IO.MemoryStream]::new()
    $sha = [Security.Cryptography.SHA256]::Create()
    try {
        $image.Save($stream, [Drawing.Imaging.ImageFormat]::Png)
        if ((Get-ClipboardVersion) -ne $before) {
            throw 'Буфер изменился во время чтения. Снова нажмите Enter.'
        }
        $bytes = $stream.ToArray()
        return @{ Bytes = $bytes; Hash = [Convert]::ToBase64String($sha.ComputeHash($bytes)) }
    } finally {
        $sha.Dispose()
        $stream.Dispose()
        $image.Dispose()
    }
}

$missing = @($products | Where-Object { $_.id -match '\A[a-z0-9][a-z0-9_-]*\z' -and -not (Test-PhotoExists $_) })
[void][IO.Directory]::CreateDirectory($imagesDirectory)
Write-Host "В каталоге $($products.Count) товаров. В очереди $($missing.Count)."
Write-Host 'Скопируйте допустимое фото через Win + Shift + S или команду браузера «Копировать изображение».'
Write-Host 'Enter — сохранить, S — пропустить, R — открыть карточку заново, Q — закончить и подключить фото.'

$savedCount = 0
$lastHash = $null
try {
    :catalog for ($i = 0; $i -lt $missing.Count; $i++) {
        $product = $missing[$i]
        if (Test-PhotoExists $product) { continue }
        Write-Host "`n[$($i + 1)/$($missing.Count)] $($product.name) · $($product.brand) · ID $($product.id)"
        $address = $null
        if (-not [Uri]::TryCreate($product.sourceUrl, [UriKind]::Absolute, [ref]$address) -or
            $address.Scheme -notin @('http', 'https')) {
            Write-Warning 'У товара нет корректной ссылки.'
            continue
        }

        do {
            $baseline = Get-ClipboardVersion
            try { Start-Process -FilePath $address.AbsoluteUri }
            catch { Write-Warning $_.Exception.Message }
            Write-Host $address.AbsoluteUri

            :prompt while ($true) {
                switch ((Read-Host 'Enter / S / R / Q').Trim().ToUpperInvariant()) {
                    'Q' { break catalog }
                    'S' { continue catalog }
                    'R' { break prompt }
                    '' {
                        if (Test-PhotoExists $product) {
                            Write-Host 'Фото уже появилось в папке.'
                            continue catalog
                        }
                        try {
                            $photo = Get-ClipboardPhoto $baseline
                            if ($photo.Hash -eq $lastHash) {
                                throw 'Это то же изображение, что для предыдущего сохранённого товара. Скопируйте другое.'
                            }
                            $fileName = $product.id + '.png'
                            $path = Join-Path $imagesDirectory $fileName
                            $temp = Join-Path $imagesDirectory ([IO.Path]::GetRandomFileName())
                            try {
                                [IO.File]::WriteAllBytes($temp, $photo.Bytes)
                                [IO.File]::Move($temp, $path)
                            } finally {
                                if (Test-Path -LiteralPath $temp) { Remove-Item -LiteralPath $temp }
                            }
                            $lastHash = $photo.Hash
                            $savedCount++
                            Write-Host "Сохранено $fileName"
                            continue catalog
                        } catch { Write-Warning $_.Exception.Message }
                        continue prompt
                    }
                    default { Write-Host 'Введите S, R, Q или нажмите Enter.'; continue prompt }
                }
            }
        } while ($true)
    }
} finally {
    Write-Host "За этот запуск сохранено $savedCount."
    & (Join-Path $PSScriptRoot 'Connect-Photos.ps1')
}
