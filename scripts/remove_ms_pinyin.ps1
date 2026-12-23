$ms = '0804:{81D4E9C9-1D3B-41BC-9E6C-4B40BF79E35E}{FA550B04-5AD7-411F-A5AC-CA038EC515D7}'
$list = Get-WinUserLanguageList
foreach ($l in $list) {
  if ($l.LanguageTag -eq 'zh-Hans-CN') {
    if ($l.InputMethodTips.Contains($ms)) {
      $l.InputMethodTips.Remove($ms) | Out-Null
      Write-Output "removed MS Pinyin"
    }
  }
}
Set-WinUserLanguageList $list -Force
Get-WinUserLanguageList | ForEach-Object {
  Write-Output ("LANG " + $_.LanguageTag)
  foreach ($t in $_.InputMethodTips) { Write-Output ("  TIP " + $t) }
}
