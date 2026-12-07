# Downloads the ONNX models into models/ and verifies SHA256:
#   bge-m3             embedding model + tokenizer (always used)
#   bge-reranker-v2-m3 cross-encoder reranker (used only when Search:Rerank:Enabled; same tokenizer as bge-m3)
# Usage: powershell -File scripts/download-model.ps1
$ErrorActionPreference = 'Stop'

$models = Join-Path $PSScriptRoot '..\models'

# SHA256 values come from the Hugging Face API (siblings[].lfs.sha256)
$files = @(
    @{ Url = 'https://huggingface.co/Xenova/bge-m3/resolve/main/onnx/model_int8.onnx'
       Path = 'bge-m3\model_int8.onnx'
       Sha256 = 'a206e10e995aa2a833924bcd725ba5dd6c3425cd34bac3cf2b5677cd2a1c51d6' },
    @{ Url = 'https://huggingface.co/BAAI/bge-m3/resolve/main/sentencepiece.bpe.model'
       Path = 'bge-m3\sentencepiece.bpe.model'
       Sha256 = 'cfc8146abe2a0488e9e2a0c56de7952f7c11ab059eca145a0a727afce0db2865' },
    @{ Url = 'https://huggingface.co/onnx-community/bge-reranker-v2-m3-ONNX/resolve/main/onnx/model_int8.onnx'
       Path = 'bge-reranker-v2-m3\model_int8.onnx'
       Sha256 = '912fc1215c2dbff6499700534bd8d31253af01573861abbfc43afd1fab6cce5d' }
)

foreach ($f in $files) {
    $path = Join-Path $models $f.Path
    New-Item -ItemType Directory -Force (Split-Path $path) | Out-Null
    $ok = (Test-Path $path) -and ((Get-FileHash $path -Algorithm SHA256).Hash -eq $f.Sha256.ToUpper())
    if ($ok) { Write-Host "OK (cached)  $($f.Path)"; continue }

    Write-Host "Downloading  $($f.Path) ..."
    curl.exe -L --fail --silent --show-error -o $path $f.Url
    if ($LASTEXITCODE -ne 0) { throw "Download failed: $($f.Url)" }

    $hash = (Get-FileHash $path -Algorithm SHA256).Hash
    if ($hash -ne $f.Sha256.ToUpper()) {
        Remove-Item $path
        throw "SHA256 mismatch for $($f.Path): got $hash"
    }
    Write-Host "OK           $($f.Path)"
}
