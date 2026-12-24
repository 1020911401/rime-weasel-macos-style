$ErrorActionPreference = 'Stop'
$list = Get-WinUserLanguageList
$list | Export-Clixml "$env:APPDATA\RimeImeHud\langlist_with_enus_backup.xml"
$new = New-WinUserLanguageList 'zh-Hans-CN'
# 保留中文下小狼毫输入法（若默认列表没有则从原列表抄 TIP）
$zh = $list | Where-Object { $_.LanguageTag -eq 'zh-Hans-CN' }
if ($zh -and $zh.InputMethodTips -and $zh.InputMethodTips.Count -gt 0) {
  $new[0].InputMethodTips.Clear()
  foreach ($t in $zh.InputMethodTips) { $new[0].InputMethodTips.Add($t) }
}
Set-WinUserLanguageList $new -Force
Get-WinUserLanguageList | ForEach-Object { Write-Output ("LANG " + $_.LanguageTag); foreach ($t in $_.InputMethodTips) { Write-Output ("  TIP " + $t) } }
