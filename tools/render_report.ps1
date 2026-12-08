param(
    [string]$Document = (Join-Path $PSScriptRoot '../docs/研究报告-第一版.docx'),
    [string]$Output = (Join-Path $PSScriptRoot '../artifacts/report-render/研究报告-第一版.pdf')
)
$ErrorActionPreference = 'Stop'
$documentPath = (Resolve-Path -LiteralPath $Document).Path
$outputPath = [IO.Path]::GetFullPath($Output)
New-Item -ItemType Directory -Force -Path (Split-Path -Parent $outputPath) | Out-Null
# 使用本机已有Word只读导出，保留模板包文件；不修改报告和模板。
$word = New-Object -ComObject Word.Application
$word.Visible = $false
$word.DisplayAlerts = 0
try {
    $doc = $word.Documents.Open($documentPath, $false, $true)
    try { $doc.ExportAsFixedFormat($outputPath, 17) }
    finally { $doc.Close(0) }
}
finally { $word.Quit() }
Write-Output $outputPath
