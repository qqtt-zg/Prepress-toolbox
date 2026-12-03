param(
    [string]$Python = 'python',
    [string]$OutputDirectory = (Join-Path $PSScriptRoot '..\..\src\WindowsFormsApp3\bin\Release\net48\win-x64\ocr')
)

$ErrorActionPreference = 'Stop'
& $Python -c 'import importlib.metadata as m, struct, sys; assert struct.calcsize("P") == 8 and sys.prefix != sys.base_prefix; pins = {"rapidocr-onnxruntime":"1.4.4","onnxruntime":"1.25.1","pyinstaller":"6.19.0"}; assert all(m.version(p) == v for p,v in pins.items()), pins'
if ($LASTEXITCODE) { throw '请先准备包含固定版本依赖的 x64 Python 构建环境。' }

$buildRoot = Join-Path ([IO.Path]::GetTempPath()) ('pitstop-ocr-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $buildRoot -Force | Out-Null
& $Python -m PyInstaller --noconfirm --onedir --name PitStopOcrWorker `
    --collect-data rapidocr_onnxruntime --collect-binaries onnxruntime `
    --copy-metadata rapidocr-onnxruntime --copy-metadata onnxruntime `
    --workpath (Join-Path $buildRoot 'work') --specpath $buildRoot `
    --distpath $OutputDirectory (Join-Path $PSScriptRoot 'pitstop_ocr_worker.py')
if ($LASTEXITCODE) { throw 'OCR 子进程打包失败。' }
