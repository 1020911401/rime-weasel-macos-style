$ErrorActionPreference = 'Stop'
$list = Get-WinUserLanguageList
$has = $false
foreach ($l in $list) { if ($l.LanguageTag -eq 'en-US') { $has = $true } }
if (-not $has) {
  $en = New-WinUserLanguageList en-US
  $list.Add($en[0])
  Set-WinUserLanguageList $list -Force
}
Get-WinUserLanguageList | ForEach-Object { Write-Output ($_.LanguageTag + ' | ' + ($_.InputMethodTips -join ' ; ')) }
