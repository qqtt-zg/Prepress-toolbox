$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$env:CODEX_APPDATA_ROOT = Join-Path $root 'sandbox'
$bin = 'D:\vibe_codeing\Prepress-toolbox\src\WindowsFormsApp3\bin\Release\net48\win-x64'
Add-Type -AssemblyName System.Windows.Forms, System.Drawing, System.Data
Add-Type -TypeDefinition @"
using System;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
public static class AuditHost {
    public static void ResolveFrom(string directory) {
        AppDomain.CurrentDomain.AssemblyResolve += (s,e) => {
            string path = Path.Combine(directory, new AssemblyName(e.Name).Name + ".dll");
            return File.Exists(path) ? Assembly.LoadFrom(path) : null;
        };
        SetDllDirectory(directory);
    }
    [DllImport("kernel32.dll", CharSet=CharSet.Unicode)] static extern bool SetDllDirectory(string path);
    [DllImport("user32.dll")] public static extern bool PrintWindow(IntPtr hwnd, IntPtr dc, uint flags);
}
"@
[AuditHost]::ResolveFrom($bin)
[Console]::SetOut([IO.TextWriter]::Null)
$exe = Get-ChildItem -LiteralPath $bin -Filter *.exe | Where-Object { $_.Name -ne 'CefSharp.BrowserSubprocess.exe' } | Select-Object -First 1
[void][Reflection.Assembly]::LoadFrom($exe.FullName)
[WindowsFormsApp3.Utils.AppSettings]::Initialize([WindowsFormsApp3.Services.FileLogger]::new((Join-Path $root 'logs')))
if ([WindowsFormsApp3.Utils.AppDataPathManager]::AppRootDirectory -ne $env:CODEX_APPDATA_ROOT) { throw 'Sandbox isolation failed' }
[WindowsFormsApp3.Utils.AppSettings]::SetValue('MaterialFormPreviewExpanded', $false)
[WindowsFormsApp3.Utils.AppSettings]::SetValue('AutoIncrementOrderNumber1', $false)
[System.Windows.Forms.Application]::EnableVisualStyles()

$sample = Join-Path $root 'Audit_Sample_80x45.pdf'
$stream = "0.96 0.97 0.98 rg 0 0 226.77 127.56 re f`n0.1 0.35 0.6 RG 0.8 w 12 12 202.77 103.56 re S`nBT /F1 15 Tf 0.1 0.15 0.2 rg 24 75 Td (AUDIT SAMPLE) Tj /F1 10 Tf 0 -22 Td (80 x 45 mm) Tj ET`n"
$objects = @(
    '<< /Type /Catalog /Pages 2 0 R >>',
    '<< /Type /Pages /Kids [3 0 R] /Count 1 >>',
    '<< /Type /Page /Parent 2 0 R /MediaBox [0 0 226.77 127.56] /Resources << /Font << /F1 4 0 R >> >> /Contents 5 0 R >>',
    '<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>',
    "<< /Length $([Text.Encoding]::ASCII.GetByteCount($stream)) >>`nstream`n${stream}endstream"
)
$pdf = "%PDF-1.4`n"
$offsets = @()
for ($i = 0; $i -lt $objects.Count; $i++) {
    $offsets += [Text.Encoding]::ASCII.GetByteCount($pdf)
    $pdf += "$($i + 1) 0 obj`n$($objects[$i])`nendobj`n"
}
$xref = [Text.Encoding]::ASCII.GetByteCount($pdf)
$pdf += "xref`n0 6`n0000000000 65535 f `n"
foreach ($offset in $offsets) { $pdf += ('{0:D10} 00000 n ' -f $offset) + "`n" }
$pdf += "trailer`n<< /Size 6 /Root 1 0 R >>`nstartxref`n$xref`n%%EOF`n"
[IO.File]::WriteAllBytes($sample, [Text.Encoding]::ASCII.GetBytes($pdf))

$materials = [Collections.Generic.List[string]]::new()
$materials.AddRange([string[]]@('PET', 'PP', 'PVC', 'PET环保', 'PET透明', 'PET哑光', 'PET镭射', 'PET磨砂', 'PET金色', 'PET银色', 'PET白色', 'PET红色', 'PET蓝色', 'PET绿色', 'PP环保'))
$form = [WindowsFormsApp3.MaterialSelectFormModern]::new($materials, $sample, 'AUDIT', 1.0, '80', '45', $null, -1, -1, -1, -1, '1', $null, $false, -1, $false)
$flags = [Reflection.BindingFlags]'Instance,NonPublic,Public'
function Set-Field($name, $value) { $form.GetType().GetField($name, $flags).SetValue($form, $value) }
function Invoke-Form($name, $arguments) {
    $method = $form.GetType().GetMethod($name, $flags)
    if ($null -eq $method) { throw "Audit method missing: $name" }
    $method.Invoke($form, $arguments)
}
function Pump-Frames { for ($i = 0; $i -lt 20; $i++) { [System.Windows.Forms.Application]::DoEvents() } }
function Capture($name) {
    Pump-Frames
    $form.Refresh()
    $image = [Drawing.Bitmap]::new($form.Width, $form.Height)
    $graphics = [Drawing.Graphics]::FromImage($image)
    $dc = $graphics.GetHdc()
    try { if (-not [AuditHost]::PrintWindow($form.Handle, $dc, 2)) { throw 'PrintWindow failed' } }
    finally { $graphics.ReleaseHdc($dc); $graphics.Dispose() }
    try { $image.Save((Join-Path $root $name), [Drawing.Imaging.ImageFormat]::Png) }
    finally { $image.Dispose() }
}
try {
    [void]$form.Handle
    $form.ShowInTaskbar = $false
    $form.TopMost = $false
    $form.StartPosition = 'Manual'
    $form.Location = [Drawing.Point]::new(40, 40)
    $form.Show()
    Pump-Frames
    $paths = [Collections.Generic.List[string]]::new()
    $paths.Add($sample)
    foreach ($name in @('示例订单_不干胶标签_80x45mm_1000张.pdf', '示例订单_圆形封口贴_45x45mm.pdf', '示例订单_长文件名用于检查列表截断_80x45mm.pdf')) { $paths.Add((Join-Path $root $name)) }
    $form.SetPendingFiles($paths)
    Set-Field '_isBatchPanelExpanded' $true
    Set-Field '_isPreviewExpanded' $true
    $form.GetType().GetField('pnlFileList', $flags).GetValue($form).Visible = $true
    [void](Invoke-Form 'UpdateFormSizeBasedOnPreviewState' @($true))
    [void](Invoke-Form 'UpdateBatchScopeButtonAppearance' $null)
    [void](Invoke-Form 'InitializePdfPreviewControl' $null)
    $preview = $form.GetType().GetField('_realPdfPreviewControl', $flags).GetValue($form)
    $loading = $preview.LoadPdfAsync($sample)
    $deadline = [DateTime]::UtcNow.AddSeconds(10)
    while (-not $loading.IsCompleted -and [DateTime]::UtcNow -lt $deadline) { [System.Windows.Forms.Application]::DoEvents() }
    if (-not $loading.IsCompleted) { throw 'PDF preview loading timed out' }
    if ($loading.IsFaulted) { throw $loading.Exception }
    foreach ($item in $form.BatchFileItems) { $item.Quantity = '1000'; $item.OrderNumber = 'A1024'; $item.LayoutInfo = '4×6 = 24' }
    [void](Invoke-Form 'RenderGroupCards' $null)
    $form.TopMost = $false
    $form.Location = [Drawing.Point]::new(40, 40)
    Capture 'light-full.png'
    $grid = $form.Controls.Find('pnlCardsContainer', $true)[0].Controls[0].Controls | Where-Object { $_ -is [System.Windows.Forms.DataGridView] } | Select-Object -First 1
    $grid.Rows[0].Selected = $true
    Capture 'light-selected.png'
    $sizes = "Version=$($exe.VersionInfo.FileVersion); Client=$($form.ClientSize); Preview=$($preview.ClientSize); Font=$($form.Font); Dpi=$($form.DeviceDpi)"
    foreach ($col in $grid.Columns) { $sizes += "`nColumn=$($col.HeaderText); Width=$($col.Width)" }
    [IO.File]::WriteAllText((Join-Path $root 'measurements.txt'), $sizes)
    Set-Field '_isPreviewExpanded' $false
    [void](Invoke-Form 'UpdateFormSizeBasedOnPreviewState' @($true))
    Capture 'light-collapsed.png'
    Set-Field '_isPreviewExpanded' $true
    [void](Invoke-Form 'UpdateFormSizeBasedOnPreviewState' @($true))
    $groups = $form.ProcessGroups
    $first = $groups[0]
    $first.Material = 'PET透明'
    $locked = [Activator]::CreateInstance($first.GetType())
    $locked.GroupId = 'audit-locked'
    $locked.GroupName = '【二组】'
    $locked.IsLocked = $true
    $locked.Material = 'PP环保'
    $locked.FilmType = '哑膜'
    $locked.MaterialType = '卷装'
    $locked.LayoutPattern = '折手'
    $locked.ColorMode = '黑白'
    $item = $first.Items[2]
    $first.Items.Remove($item)
    $locked.Items.Add($item)
    $groups.Add($locked)
    [void](Invoke-Form 'RenderGroupCards' $null)
    [void](Invoke-Form 'RefreshGroupSummaryHeader' $null)
    Capture 'light-groups.png'
    $themeManager = [WindowsFormsApp3.Services.ThemeManager]::new([WindowsFormsApp3.Services.FileLogger]::new((Join-Path $root 'theme-logs')))
    $form.ApplyTheme($themeManager.GetThemeByName('深色'))
    Capture 'dark-groups.png'
    Write-Output $sizes
}
finally { $form.Dispose() }
