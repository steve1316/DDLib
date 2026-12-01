# Spike helper: click, press keys and screenshot the game.
# Usage: dd.ps1 shot | dd.ps1 click X Y | dd.ps1 key ESC
# X and Y are in half-size screenshot pixels.
param([string]$cmd, $a, $b)
Add-Type -AssemblyName System.Drawing, System.Windows.Forms
Add-Type -Namespace W -Name U -MemberDefinition @'
[DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
[DllImport("user32.dll")] public static extern void mouse_event(uint f, uint dx, uint dy, uint d, IntPtr e);
'@
$p = Get-Process Darkest -ErrorAction Stop
[W.U]::SetForegroundWindow($p.MainWindowHandle) | Out-Null
Start-Sleep -Milliseconds 150
switch ($cmd) {
  'click' { [System.Windows.Forms.Cursor]::Position = New-Object System.Drawing.Point ([int]$a * 2), ([int]$b * 2); Start-Sleep -Milliseconds 80; [W.U]::mouse_event(2,0,0,0,[IntPtr]::Zero); Start-Sleep -Milliseconds 60; [W.U]::mouse_event(4,0,0,0,[IntPtr]::Zero) }
  'key'   { [System.Windows.Forms.SendKeys]::SendWait("{$a}") }
}
if ($cmd -ne 'shot') { Start-Sleep -Milliseconds 1200 }
$f = "$env:TEMP\claude\dd_shot.png"
$screen = [System.Windows.Forms.Screen]::PrimaryScreen.Bounds
$bmp = New-Object System.Drawing.Bitmap $screen.Width, $screen.Height
[System.Drawing.Graphics]::FromImage($bmp).CopyFromScreen(0, 0, 0, 0, $bmp.Size)
(New-Object System.Drawing.Bitmap $bmp, ($screen.Width / 2), ($screen.Height / 2)).Save($f)
$f
