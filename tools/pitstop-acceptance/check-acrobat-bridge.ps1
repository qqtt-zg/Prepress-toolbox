param(
    [string]$ToolboxDirectory = (Join-Path $env:ProgramFiles 'PitStop Helper VM Test'),

    [Parameter(Mandatory)]
    [string]$ExpectedPdf,

    [ValidateRange(1, 100000)]
    [int]$ExpectedPage = 1,

    [ValidateSet('Saved', 'Dirty')]
    [string]$ExpectedState = 'Saved',

    [ValidateRange(1, 50)]
    [int]$Samples = 10,

    [ValidateRange(0, 60)]
    [int]$SwitchWindowSeconds = 5
)

$ErrorActionPreference = 'Stop'
$expectedPath = [IO.Path]::GetFullPath($ExpectedPdf)
$jsonAssembly = Join-Path $ToolboxDirectory 'Newtonsoft.Json.dll'
$toolboxAssembly = Join-Path $ToolboxDirectory '大诚重命名工具.exe'
[void][Reflection.Assembly]::LoadFrom($jsonAssembly)
$assembly = [Reflection.Assembly]::LoadFrom($toolboxAssembly)
$type = $assembly.GetType('WindowsFormsApp3.Services.AcrobatActiveFileResolver', $true)
$resolver = [Activator]::CreateInstance($type, $true)
$token = [Threading.CancellationToken]::None

if ($SwitchWindowSeconds -gt 0) {
    Write-Host "请在 $SwitchWindowSeconds 秒内切回 Acrobat 的目标文件和页，并保持该窗口在前台。"
    Start-Sleep -Seconds $SwitchWindowSeconds
}

$elapsed = @()
$session = $null
$previousSeq = 0
$seen = [Collections.Generic.HashSet[guid]]::new()
for ($sample = 1; $sample -le $Samples; $sample++) {
    $watch = [Diagnostics.Stopwatch]::StartNew()
    $state = $resolver.RequestAsync($token).GetAwaiter().GetResult()
    $watch.Stop()

    if ($null -eq $state) {
        throw "第 $sample 次没有收到与当前前台窗口匹配的新采样。"
    }

    if (-not $state.HasActiveDoc -or $state.PageNumber -ne $ExpectedPage -or
        -not [StringComparer]::OrdinalIgnoreCase.Equals($state.FilePath, $expectedPath)) {
        throw "第 $sample 次采样返回的文件或页码与预期不符。"
    }

    $isExpectedState = if ($ExpectedState -eq 'Saved') {
        $state.NeedsSave -eq $false -and $state.CanReadSavedPage
    } else {
        $state.NeedsSave -eq $true -and -not $state.CanReadSavedPage
    }
    if (-not $isExpectedState) {
        throw "第 $sample 次的保存状态或读盘许可与预期不符。"
    }

    if (($null -ne $session -and $session -ne $state.SessionId) -or
        $state.Seq -le $previousSeq -or $null -eq $state.RequestNonce -or
        -not $seen.Add([guid]$state.RequestNonce)) {
        throw "第 $sample 次会话、序号或请求号与前序结果冲突。"
    }

    $previousSeq = $state.Seq
    $session = $state.SessionId
    $elapsed += $watch.Elapsed.TotalMilliseconds
}

$sorted = @($elapsed | Sort-Object)
$p95Index = [int][Math]::Ceiling($sorted.Count * 0.95) - 1
$midpoint = ($sorted.Count - 1) / 2.0
$median = ($sorted[[int][Math]::Floor($midpoint)] + $sorted[[int][Math]::Ceiling($midpoint)]) / 2.0
[pscustomobject]@{
    Samples = $Samples
    Page = $ExpectedPage
    SaveState = $ExpectedState
    MedianMs = [Math]::Round($median, 1)
    P95Ms = [Math]::Round($sorted[$p95Index], 1)
    MaxMs = [Math]::Round($sorted[-1], 1)
} | ConvertTo-Json -Compress
