<#
.SYNOPSIS
    ストアの宣伝用の画像（SVG）を PNG にします。

.DESCRIPTION
    Microsoft Edge のヘッドレス モードで SVG を描き、透明な部分の無い 24 ビットの PNG にして保存します。
    ストアの宣伝用の画像（16:9 Super hero art）は、透明な部分を入れてはいけないためです。

.EXAMPLE
    pwsh tools\StoreImages\render.ps1 -Svg tools\StoreImages\super-hero-art-ja.svg -Out artifacts\store-images\ja-JP\super-hero-art.png
#>
param(
    [Parameter(Mandatory)] [string]$Svg,
    [Parameter(Mandatory)] [string]$Out,
    [int]$Width = 3840,
    [int]$Height = 2160
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

$edge = @(
    "${env:ProgramFiles(x86)}\Microsoft\Edge\Application\msedge.exe",
    "$env:ProgramFiles\Microsoft\Edge\Application\msedge.exe"
) | Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $edge) { throw 'Microsoft Edge が見つかりません。' }

$svgPath = (Resolve-Path $Svg).Path
$outPath = [IO.Path]::GetFullPath($Out)
New-Item -ItemType Directory -Force ([IO.Path]::GetDirectoryName($outPath)) | Out-Null

# 作業用のフォルダー（Edge のプロファイルと、描いたままの画像）
$work = Join-Path ([IO.Path]::GetTempPath()) ('KotoListStoreImage-' + [guid]::NewGuid())
New-Item -ItemType Directory $work | Out-Null
try {
    $raw = Join-Path $work 'raw.png'
    $edgeArgs = @(
        '--headless=new', '--disable-gpu', '--hide-scrollbars', '--no-first-run',
        "--user-data-dir=$(Join-Path $work 'profile')", "--window-size=$Width,$Height",
        "--screenshot=$raw", ([Uri]$svgPath).AbsoluteUri
    )
    Start-Process -FilePath $edge -ArgumentList $edgeArgs -Wait -WindowStyle Hidden
    if (-not (Test-Path $raw)) { throw 'Edge で画像を描けませんでした。' }

    # 24 ビット（透明な部分なし）にして保存する
    $src = [System.Drawing.Bitmap]::new($raw)
    try {
        if ($src.Width -ne $Width -or $src.Height -ne $Height) {
            throw "描いた画像の大きさが $($src.Width) x $($src.Height) です（$Width x $Height のはず）。"
        }
        $dst = [System.Drawing.Bitmap]::new($Width, $Height, [System.Drawing.Imaging.PixelFormat]::Format24bppRgb)
        try {
            $g = [System.Drawing.Graphics]::FromImage($dst)
            $g.Clear([System.Drawing.Color]::White)
            $g.DrawImageUnscaled($src, 0, 0)
            $g.Dispose()
            $dst.Save($outPath, [System.Drawing.Imaging.ImageFormat]::Png)
        }
        finally { $dst.Dispose() }
    }
    finally { $src.Dispose() }
}
finally {
    Remove-Item $work -Recurse -Force -ErrorAction SilentlyContinue
}

Write-Host "saved: $outPath"
