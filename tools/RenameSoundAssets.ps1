# P10-4: ffdec_export/assets/sounds/*_Snd{M}.{wav,mp3} を audio/se/Snd{M}.{ext} へリネームコピー。
# 176ファイル（Snd0..175）。元アセットは変更しない。.import は Godot エディタが生成。
[CmdletBinding()]
param(
    [string]$Source = (Resolve-Path "ffdec_export/assets/sounds"),
    [string]$Dest = "audio/se"
)

if (-not (Test-Path -LiteralPath $Dest)) {
    New-Item -ItemType Directory -Path $Dest | Out-Null
}

$copied = 0
$skipped = 0
Get-ChildItem -LiteralPath $Source -File | ForEach-Object {
    if ($_.Name -match '^(\d+)_Snd(\d+)\.(wav|mp3)$') {
        $soundNo = [int]$matches[2]
        $ext = $matches[3]
        $destPath = Join-Path $Dest "Snd${soundNo}.${ext}"
        if (-not (Test-Path -LiteralPath $destPath)) {
            Copy-Item -LiteralPath $_.FullName -Destination $destPath
            $copied++
        } else {
            $skipped++
        }
    }
}
Write-Host "RenameSoundAssets: copied=$copied skipped=$skipped dest=$Dest"
