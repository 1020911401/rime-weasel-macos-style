# Rime / 小狼毫 仿 macOS 输入法体验（窄网格候选窗 + 居中切换 HUD）

针对 Windows 的 **小狼毫 Weasel 0.18 + 雾凇拼音 (rime-ice)** 的一套定制：

- **候选窗**：默认单行 5 个（不补等宽，候选间距 8px 自然紧凑、高亮框贴字）；按 `↑/↓` 展开成 **4 排 × 5 列（20 个）**（等宽格子 `TARGET=8` 4 汉字宽、`max_width=520`）；`←/→` 逐词，`↑/↓` 跳排同列，`1-5` 选当前排上屏，右侧有 `< >` 翻页箭头
- **输入法状态 HUD**：屏幕正中弹出 macOS 风格的深色圆角方块，显示「中」/ `abc` / `ABC`（英文大小写随 Caps Lock 区分），约 0.8 秒淡出
- **联想输入**：上屏后自动给下一词候选（`librime-predict`；Weasel 0.18 的 `rime.dll` 已内置 `predictor` / `predict_translator`，需放 `predict.db`）
- **超长输入保护**：拼音预编辑太长时只显示末尾 32 字符并前置 `…`；超长候选只截断显示（`candidate_abbreviate_length: 6`，实际上屏仍是完整词）
- **语音输入（可选）**：`Ctrl+Alt+V` 开始/结束离线语音听写（Windows 自带中文 SAPI 识别器），识别结果直接输入当前光标处；需要可用的麦克风
- **操作速查弹窗**：`Ctrl+Alt+H`（或任务栏托盘图标 →「输入法操作说明」，双击托盘图标也行）居中弹出深色圆角卡片，列出中英切换 / 选词 / 展开 / 翻页 / 英文补全 / 联想 / 语音全部热键；点任意处或再按热键关闭，12 秒自动消失
- **切换图标**：把小狼毫语言栏/托盘里的默认图标换成 macOS 风格的深色圆角 `中` / `A` 图标（`rime-config/icons/`）
- **Ctrl+空格**：`中` / `abc` 切换（通过移除微软拼音，让 Ctrl+Space 直接控制小狼毫中英模式）；**不再安装英语(美国)键盘、也不再占用 Win+空格**（留给 WinRust 聚焦搜索）

> 本仓库是个人自用配置提取，依赖 Weasel 0.18 / librime 1.18 与 rime-ice；请先备份自己的 `%APPDATA%\Rime`。

## 目录结构

```
rime-config/                   复制到 %APPDATA%\Rime\ 的内容
  default.custom.yaml          候选窗 page_size=5、1-5 重复 4 组的标签、箭头配色
  rime_ice.custom.yaml         网格/语法模型/图标 (schema/icon, schema/ascii_icon)
  weasel.custom.yaml           窄网格样式：间距、margin、max_width=540、inline_preedit=false、配色
  lua/grid_nav.lua             ↑↓ 展开/收起、方向键/数字导航（运行时切 Schema 实现 5↔20 个候选）
  lua/grid_pad.lua             等宽候选单元（comment 补 U+3000；4 字候选补零宽字符；影子候选重建）
  icons/ime_zh.ico, ime_en.ico macOS 风格深色圆角「中」/「A」图标
hud/                           ImeHud 居中 HUD + 速查弹窗 + 托盘（C# / WinForms，.NET Framework 4.x）
  ImeHud.cs                    切换 HUD / 按应用学习 / 托盘图标 / Ctrl+Alt+H 热键
  HelpOverlay.cs               速查卡片 HelpForm、热键窗口 HotkeyWindow（--help 可单独预览）
  build.bat                    用系统自带 csc.exe 编译
  install.ps1                  编译、安装到 %LOCALAPPDATA%\Programs\RimeImeHud、开机自启并启动
voice/                         语音听写（C# / System.Speech 离线 SAPI）
  VoiceInput.cs
  build.bat / install.ps1
tools/MakeIcons.cs             生成 ime_zh.ico / ime_en.ico（可选）
scripts/                       可选的系统语言列表调整脚本（先看 README 再跑）
```

## 安装 Rime 配置

### 新电脑一键安装（推荐）

前提：这台电脑已装好 小狼毫 Weasel 0.18 和 雾凇拼音 rime-ice（能正常打中文）。然后在仓库根目录：

```powershell
powershell -ExecutionPolicy Bypass -File .\scripts\install-all.ps1
```

脚本会：备份 `%APPDATA%\Rime` → 复制本项目 custom yaml / `lua` / `icons` → 缺 `predict.db` 时自动下载 → `WeaselDeployer /deploy` 并重启 WeaselServer → 依次运行 `hud`、`voice`、`english` 三个 `install.ps1`（编译、装到 `%LOCALAPPDATA%\Programs\`、写开机自启、启动）。
可选参数：`-SkipPredictDb`、`-SkipWeaselRestart`。万象语法模型 `wanxiang-lts-zh-hans.gram`、麦克风、移除微软拼音（Ctrl+空格 才直接切小狼毫中/英）仍按下面步骤手动处理。

每台机器独立、不随仓库走的东西：`%APPDATA%\RimeImeHud\*`（按应用切换习惯 `app_prefs.txt`、个人英文词库 `english_user.txt`、状态 `state.txt` 等，程序首次运行会自动生成默认值）。

### 手动安装（旧步骤）

1. 备份：`xcopy /E /I /Y "%APPDATA%\Rime" "%APPDATA%\Rime.bak"`
2. 把 `rime-config/` 下的内容复制进 `%APPDATA%\Rime\`（同名 `.custom.yaml` 按需合并，不要覆盖你已有的其它定制）：
   - `default.custom.yaml`
   - `rime_ice.custom.yaml`
   - `weasel.custom.yaml`
   - `lua/grid_nav.lua`、`lua/grid_pad.lua`
   - `icons/ime_zh.ico`、`icons/ime_en.ico`
4. （可选，旧版 predictor 用；现在联想由 Lua 实现，不需要它）下载 `predict.db`（约 7.5 MB）放到 `%APPDATA%\Rime\predict.db`：
   ```powershell
   # 网络直连 GitHub 慢可用 gh-proxy 前缀
   curl.exe -L "https://github.com/rime/librime-predict/releases/download/data-1.0/predict.db" -o "$env:APPDATA\Rime\predict.db"
   ```
   `predict.db` 来自 [rime/librime-predict](https://github.com/rime/librime-predict) 的 `data-1.0` release。没有它时普通打字正常，只是不会出现上屏后的联想候选（也可以把 `rime_ice.custom.yaml` 里的 `prediction`、`predictor`、`predict_translator` 几行去掉）。
5. 部署并重启：
   ```bat
   "C:\Program Files\Rime\weasel-0.18.0\WeaselDeployer.exe" /deploy
   ```
   然后结束并重新启动 `WeaselServer.exe`（任务栏托盘退出→再开，或 PowerShell：
   `Get-Process WeaselServer | Stop-Process -Force; Start-Process 'C:\Program Files\Rime\weasel-0.18.0\WeaselServer.exe'`）。

注意：
- `rime_ice.custom.yaml` 里的 `grammar/*` 指向万象语法模型 `wanxiang-lts-zh-hans.gram`（放 `%APPDATA%\Rime\`）；没有该文件也能用，只是少了整句语法打分。
- `grid_nav.lua` 首次启动时会读取 `%APPDATA%\Rime\build\rime_ice.schema.yaml` 自动生成 `build\rime_ice_expand.schema.yaml`（`page_size: 20`），这是展开 4 排的关键；每次 `WeaselDeployer /deploy` 后首次启动会重新生成。
- 若不用 4 排展开：删掉 `lua/grid_nav.lua`、`rime_ice.custom.yaml` 里的 `engine/processors/@before 6` 和 `engine/filters/+`，并把 `menu/page_size` 改回习惯值即可。

## 快捷键与行为

| 操作 | 收起（单行 5 个） | 展开（4 排 × 5 列 = 20 个） |
|---|---|---|
| `← / →` | 逐词移动（跨页） | 逐词移动（跨行/跨页） |
| `↑ / ↓` | 展开；`↓` 落到下一排同列，`↑` 保持当前列 | 跳上/下一排同列；第一排按 `↑` 收回收起；末排按 `↓` 翻下一页 |
| `1`-`5` | 选当前页第 n 个上屏 | 选当前排第 n 个上屏 |
| 空格 | 上屏高亮项 | 上屏高亮项并收回收起 |
| `Page_Up/Page_Down`、`-`/`=`、右侧 `< >` | 翻页（每次 5 个） | 翻页（每次 20 个） |
| `Esc` / 删光输入 | 取消 | 取消并收起 |

- 标点、回车、数字、空格、点击候选等**任何方式上屏后都会自动收回单行**（`grid_nav.lua` 的 `commit_notifier` 钩子 + Esc/Backspace 分支；一次性 property 守卫避免重复连接）。
- 展开/收起通过 `Engine:apply_schema(Schema("rime_ice_expand"/"rime_ice"))` 切 Schema（`Schema::page_size_` 是加载时缓存的，无法用 config 热改），代价是切换瞬间约 0.1 秒；常规打字 ~1–3 ms/键。
- 流畅度：外挂助手对前台输入法的同步询问已调轻，避免拖慢打字和光标移动——ImeHud 轮询 30→70ms、`SendMessageTimeout` 超时 60→15ms；英文补全定时器 150→250ms、超时 60→15ms。
- 展开网格对齐：`grid_pad.lua` 的 `width_of` 按显示宽度计（CJK=2、ASCII=1；emoji 的 VS16/ZWJ/肤色/键帽整体按 2），单字/双字/emoji 候选都补到同一格宽（4 字），4 排 5 列上下对齐；布局仍按 Weasel 的候选文字左对齐（没有水平居中项），收紧格子/间距即可减少留白。
- 已知近似：展开时 `grid_pad` 用等宽填充把每行定成 5 个，宽度按 4 个汉字；>4 字的长词不会补齐，同一行多个长词（>8 字）偶尔会把行提前折掉。要更宽可同步调大 `lua/grid_pad.lua` 的 `TARGET` 和 `weasel.custom.yaml` 的 `max_width`（T10→540、T12→650 配 spacing8；改间距/字号需重新估算）。
- 超长输入：Weasel 0.18 的预编辑行不支持真正折行，所以用 `translator/preedit_format` 的正则 `xform/^.{1,}(.{32})$/…$1/` 只显示最后 32 个字符；候选显示用 `style/candidate_abbreviate_length: 6` 截成 `前5字...末字`，**上屏仍是完整文本**。
- 联想占位时按其它键（标点 `-` `.` `,` `;`、字母、数字 6-0、Ctrl+C 等）会**先取消联想再按正常流程处理**（否则 `-` 会被 key_binder 的 `minus: Page_Up when has_menu` 当成翻页吞掉，微信里连打 `-----` 表现为卡住、既不联想也不上屏）；`←/→/Home/End/Enter/Shift+Enter/Shift+空格` 同样清掉占位后放行给应用（微信里移动光标/换行/发送不会被输入法吞掉）；**`Tab` 或数字 `1`-`5` 采纳联想词**（Tab 采纳当前高亮项，`pred_pre.lua` 在 key_binder 之前拦截）；**空格只取消联想（不选词、不输出空格）**
- 联想总开关：`Ctrl+Alt+P` 开/关（F4 方案选单里的「关闭联想/开启联想」也可），切换不弹提示；状态记在 `%APPDATA%\RimeImeHud\prediction_off.txt`（文件存在=关闭），重启小狼毫或展开/收起切 Schema 后仍保持；关闭时立刻清掉正在显示的联想
- 完整内容停止联想：一次上屏 ≥6 个字（整词/整句，`grid_nav.lua` 顶部 `STOP_LEN`）本轮不弹联想（上下文保留，下一词照常）；上屏以句末语气词结尾（吗/呢/吧/啊/呀/哦/嘛/啦/喽/咯/哇/噢/哈）视为句子结束，清空上下文且不联想；标点/英文/数字/回车本来就走非中文分支自动清空
- 联想占位清理：`pred_pre.lua`（挂在 processor 第 0 位，早于 predictor）在每次组合清空/失焦/选完联想词时先关 `prediction` 选项，只在真实中文上屏的那次打开，避免留下「零长度联想占位」空窗（表现为只有 ‸ 与小状态图标的一条小窗，会吞掉微信里的方向键/Shift+Enter）
- 中文联想（自研 Lua，不再依赖 predict.db）：`lua/pred_pre.lua` 在中文上屏后造一个零长度预测段（tags `prediction/placeholder`，用 map 形式赋值）并 `env.engine:compose(ctx)` 让引擎翻译；`lua/pred_zh.lua` 翻译器把所有来源的候选**统一打分重排**（本地离线 n-gram，不联网）：个人历史（`zh_history.txt`，最近 4000 词：前 3 词→下一词 > 前 2 词→下一词 > 上一词→下一词 > 最近 3~12 字→下一词，权重最高）+ 导入语料（`zh_ctx.txt` 3~12 字上下文、`zh_bi.txt` 词级 bigram、`zh_tri.txt` 词级 trigram、`zh_uni.txt` 词频）+ 词库搭配（`pred_extra.txt`，2~4 字前缀按位置/前缀长度给分）——最多 5 个、去重、过滤 emoji；没有数据就不弹窗。联想态按 `1`-`5` 或 `Tab` 选词（Tab 采纳当前高亮项，在 `pred_pre.lua` 里 handle，早于 key_binder 的 Tab→Shift+Right）、**空格只取消联想（不选词、不输出空格）**、`←/→/Enter` 等直接放行给应用、`BackSpace`/`Esc` 清掉联想；预测选完不连环联想。上屏的中文词会自动追加到 `RimeImeHud/zh_history.txt` 用于个人联想学习（删掉该文件即可重置）。个人历史里的搭配要**出现 ≥2 次**才给全分，只出现过 1 次的多半是随手输入（如打问题时连着打了「今天」「其他」）只给小分，不会把通用词压下去。
- Weasel 的右侧翻页箭头只能是水平 `< >`（源码写死，非 ▲▼），且只在 `inline_preedit: false` 时绘制，因此拼音预编辑会显示在候选窗上方一行而不是行内。

## 切换 HUD 与图标

### HUD（ImeHud）

```powershell
powershell -ExecutionPolicy Bypass -File .\hud\install.ps1
```

- 单实例 WinForms，无托盘、无控制台，自启写入 `HKCU\Software\Microsoft\Windows\CurrentVersion\Run\RimeImeHud`
- 触发：
  - `Ctrl+空格` 切换小狼毫中文/英文模式：`中` ↔ `abc` / `ABC`
  - 中文 ↔ 英文 由 `WM_IME_CONTROL / IMC_GETCONVERSIONMODE` 的 `IME_CMODE_NATIVE` 位读取真实状态（读不到时回退到 tail `rime.weasel.INFO` 的 `updated option: ascii_mode`）
  - Caps Lock 打开时英文显示 `ABC`，关闭显示 `abc`
- 尺寸：100px 圆角方块（约 1080p 屏高 9%），字号 44/27，淡入 90ms + 停留 560ms + 淡出 190ms
- 自测：`ImeHud.exe --preview` 依次展示「中」「ABC」；日志（调试用）写到 `%TEMP%\RimeImeHud.log`（仅显示状态时写一行，可删）

### Ctrl+空格 与系统语言列表

Windows 的 Ctrl+空格 默认在**同语言多个输入法间切换**。如果系统里同时有「微软拼音 + 小狼毫」，Ctrl+空格 会把输入法切到默认的微软拼音，而不是切小狼毫的中/英。本仓库采用：

1. 中文(简体，中国) 下**只保留小狼毫**（移除微软拼音）→ Ctrl+空格 直接切换小狼毫 中/英
2. 若 Win+空格 要留给其它工具（如 WinRust 聚焦搜索），语言列表只保留 中文(简体，中国) 的小狼毫即可（见 scripts/remove_en_us.ps1）；英文用 Ctrl+空格 在小狼毫内部切

`scripts/remove_ms_pinyin.ps1` 与 `scripts/add_en_us.ps1` 可做这两步；运行前先：

```powershell
Get-WinUserLanguageList | Export-Clixml "$env:USERPROFILE\Desktop\langlist_backup.xml"
```

需要恢复微软拼音时可在「设置 → 时间和语言 → 语言和区域 → 中文(简体，中国) → 语言选项 → 添加键盘」添加，或用备份的 xml 恢复。

### 操作速查弹窗（Ctrl+Alt+H）

- `Ctrl+Alt+H` 或托盘图标右键 →「输入法操作说明」（双击托盘图标同样触发）居中弹出速查卡片
- 深色圆角卡片，分组列出：中文输入（中英切换 / 1-5 选词 / 空格 / ←→ / ↑ 展开 / 展开后 ↑↓ / Esc / v 模式）、英文与联想、语音、其他（翻页 / 点击候选）
- 关闭：点卡片任意处、再按一次 `Ctrl+Alt+H`、或 12 秒后自动消失；卡片不抢焦点（`WS_EX_NOACTIVATE`），弹出时可直接继续打字
- 单独预览：`ImeHud.exe --help`
- 托盘图标 = `%APPDATA%\Rime\icons\ime_zh.ico`；托盘菜单还有「退出」

### 图标

- 通过 `schema/icon` / `schema/ascii_icon` 指向 `%APPDATA%\Rime\icons\ime_zh.ico`、`ime_en.ico`；语言文字栏/托盘状态图标显示深色圆角「中」/「A」

`schema/icon` 与 `schema/ascii_icon` 指向 `%APPDATA%\Rime\icons\ime_zh.ico` / `ime_en.ico`（尺寸 16–64px，深色圆角底 + 白字「中」/「A」）。修改配色可改 `tools/MakeIcons.cs` 后重新运行：
```bat
csc /nologo /target:exe /out:MakeIcons.exe /r:System.Drawing.dll MakeIcons.cs
MakeIcons.exe
```

### 个人联想语料导入（聊天记录 / 文案 / 文档）

```powershell
# 例：把导出的聊天 txt、自己写的文案、文档喂给联想（目录会递归收集 .txt/.md）
python tools\import_corpus.py "D:\chat_export" "C:\Users\z\Desktop\和美佳" "C:\Users\z\Desktop\公众号文章"
```

- 切词用雾凇词库正向最大匹配，写到 `%APPDATA%\RimeImeHud\zh_corpus.txt`（每行一个词，`__BRK__` 为句子边界），同时生成 `zh_ctx.txt`（最近 3~12 字 → 下一词及次数）、`zh_uni.txt`（词频）、`zh_bi.txt`（词级 bigram，次数 ≥2）、`zh_tri.txt`（词级 trigram，次数 ≥2）用于打分重排
- 联想上下文是**整句**：`grid_nav.lua` 每次中文上屏后把 `pred_ctx` 累积到最多 48 字（遇到标点/换行/非中文自动断开），并记录 `pred_w1~w3` 最近三个词；`pred_zh.lua` 的 `CTX_MAX = 12` 决定最长匹配的 n-gram 字数，改它要同步 `tools/import_corpus.py` 的 `MAX_CTX` 并跑一次 `python tools\import_corpus.py --rebuild`（只重算统计文件，不重新切词）
- 联想时：`zh_history.txt`（实时上屏，最近 4000 个词）> `zh_ctx.txt`（导入语料的句子上下文）> 词库搭配表；删掉 `zh_history.txt`/`zh_corpus.txt`/`zh_ctx.txt` 即可重置个人学习
- 想让联想更贴你的行业词，把聊天记录导出成 txt（QQ：聊天记录管理 → 导出消息记录为 txt；微信 PC 4.x 没有官方 txt 导出，可选复制聊天文字另存为 txt）丢进去再跑一次脚本，重启小狼毫即可生效

## 语音输入（可选）

```powershell
powershell -ExecutionPolicy Bypass -File .\voice\install.ps1
```

- 热键 **`Ctrl+Alt+V`** 开始/结束听写；听写时屏幕中央 HUD 显示「听」+ 右上角红点
- 使用 Windows 自带的中文离线识别器（SAPI `MS-2052-80-DESK`，本机已安装），识别结果用 `SendInput` Unicode 直接打进当前光标处；中文词间多余空格会自动去掉
- **需要麦克风处于可用状态**：本机目前只有已配对的蓝牙耳机（vivo TWS 3i / T06，未连接），没有内置麦克风；先在系统里连接蓝牙耳机并在「声音设置 → 输入」选为默认输入设备。没有麦克风时按热键会提示「无麦克风」
- 离线 SAPI 准确率一般（适合短句/词），如果追求手机输入法级听写准确率，需要再接在线 ASR（讯飞/OpenAI Whisper 等，需要 API Key）；这台 Xeon X5550 无 AVX2，本地 whisper 速度也不划算
- 代码在 `voice/VoiceInput.cs`，热键里的 `Keys.V` 可改；安装脚本会写入 `HKCU\...\Run\RimeVoiceInput` 开机自启

- 中文联想候选会用 OpenCC `t2s` 繁转简（原 predict.db 为繁体语料），上屏也是简体；清空/失焦/选完联想后由 `pred_pre.lua` 关闭 prediction，避免残留零长度占位吞掉微信的 `←/→`、`Shift+Enter` 等键
- 个性词库 `english_user.txt` 采用 14 天半衰期时间衰减：长期不用的词权重降到 15% 下限

### 按应用自动切换输入法（多次手动切换学习）

- ImeHud 会记录**你在同一应用窗口里手动切换中/英**的事件（`Ctrl+空格` 切小狼毫中/英，HUD 检测到状态变化时算一次；不再使用 Win+空格），存入 `%APPDATA%\RimeImeHud\app_prefs.txt`（每 app 保留最近 6 次，如 `hermes=en,zh,en`）
- **不是首次就记**：最近 6 次里同一状态至少出现 **3 次且严格多于另一状态** 才建立该 app 偏好；平手/不足不自动切
- **只在鼠标左键点击聚焦应用时触发**：全局低级鼠标钩子，左键按下 ~150ms 后取前台窗口进程名；若该 app 已有偏好且当前中/英状态不同，则自动切换（全部用和 Ctrl+Space 等效的 conversion mode 切换，不再占用/模拟 Win+空格；自动切换期间 1.8s 不计入学习）
- Alt+Tab/程序切前台不触发；自动切换走现有 HUD 提示（中/abc/ABC）
- 要清空某个 app 的偏好直接删 `app_prefs.txt` 对应行或删文件后重启 HUD

## 英文联想补全（可选）

```powershell
powershell -ExecutionPolicy Bypass -File .\english\install.ps1
```

- 仅在**英文模式**（Ctrl+Space 切到小狼毫英文 / 或 ENG 键盘）且当前 app 不在排除名单时生效
- 输入英文前缀（≥2 字母）弹出候选条（最多 5 个，来自 `%APPDATA%\RimeImeHud\english_words.txt`，约 4 万词，OpenSubtitles 词频 + Google 1 万词加权排序）
- **英文拼写自动更正（仿 iOS）**：打错的词（Damerau-Levenshtein ≤1，长度≥6 允许 ≤2，且只纠正常见词）在候选里排第一；按空格时自动替换成正确词并补空格（`teh`→`the`、`recieve`→`receive`）；全大写缩写 / camelCase 不改；代码和终端窗口仍被排除
- 选词方式和中文输入法一致：`1`-`5`（含小键盘）直接选第 n 个补全；鼠标悬停高亮、点击即选；`↑/↓` 移动高亮；`Tab` 采纳当前高亮项（IDE 风格）；`Esc` / 空格 / 标点 / 回车 / 点在别处关闭；保持你敲的大小写风格（全小写、首字母大写、全大写）
- **代码/终端默认不启用**：排除名单在 `%APPDATA%\RimeImeHud\english_exclude.txt`（默认含 windowsterminal/wt/cmd/powershell/code/cursor/devenv/idea64/pycharm64/…），可按需增删
- 英文 bigram 排序：`english_bigrams.txt`（150,000 条高频词对，来自 Google 2-word ngram 数据，`w1	w2	count`），输入当前词前会看上一个已输入的词，如 `thank → yo` 优先 you，`good → mo` 优先 morning；无 bigram 时退回词频/个人学习排序
- 个性化学习：`Tab` 采纳的候选、以及打完整并上屏的已知英文词会记录到 `%APPDATA%\RimeImeHud\english_user.txt`（`word=次数`），同一优先级下会优先出你常用的词
- 仅做英文**词前缀补全**，不做自动大写/自动更正；自动切换中英文仍由 ImeHud 的按 app 习惯逻辑负责

## 中文拼音拼写容错（仿 iOS 纠错）

- `tools/build_pinyin_map.py` 从雾凇词库生成 `lua/pinyin_map.txt`（10.7 万条拼音 → 常用词；常见词 + 你语料里的词）
- `pred_zh.lua` 在普通输入时检查：输入的拼音不是某个词的拼音时，尝试「相邻字母颠倒 → 删一个字母 → 按到相邻键」找对应拼音，把正确词放在候选最前面（如 `jitnian`→今天、`jintiann`→今天、`fukejaincha`→妇科检查）
- 只对纯字母、长度 ≥4 的整段拼音生效；拼音本身合法时不插手

## 许可

MIT