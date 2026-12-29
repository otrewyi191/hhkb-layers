# HHKB Layers

[![Windows Release](https://github.com/otrewyi191/hhkb-layers/actions/workflows/release.yml/badge.svg?branch=main)](https://github.com/otrewyi191/hhkb-layers/actions/workflows/release.yml)

为 HHKB 等紧凑键盘设计的 Windows 改键工具。可以按应用或网页自动切层，也可以用键盘、鼠标侧键或 XInput 手柄手动切换。提供中文界面、按键预览和最多 12 个自定义层。

**[下载最新 Windows 便携包](https://github.com/otrewyi191/hhkb-layers/releases/latest/download/HHKB-Layers-Windows.zip)** · [SHA-256 校验文件](https://github.com/otrewyi191/hhkb-layers/releases/latest/download/HHKB-Layers-Windows.zip.sha256) · [历史版本](https://github.com/otrewyi191/hhkb-layers/releases)

系统要求为 Windows 10 / 11 和 .NET Framework 4.8。免安装，无需驱动。1.3 便携包附带 **Workflowy 自动层和鼠标侧键 2 循环方案**。如果不使用鼠标侧键，单独运行没有配置文件的 EXE 即可加载内置 Tab 方案。

![HHKB Layers 的 Workflowy 层](docs/workflowy.png)

## 第一次使用

1. 如果旧版还在运行，右键托盘图标选择 **退出**。把 `HHKB-Layers-Windows.zip` 完整解压到单独的可写目录，打开 `HHKBLayers.exe`。升级时请保留原来的 `layers.xml`，需要沿用设置时再将其复制到新目录。每次打开都处于暂停状态。
2. 点 **试按键盘**，点击弹窗里的 **下一层**，再按 A。重复四次，确认分别看到左侧桌面快捷键、Home、窗口左贴靠快捷键、字母 A。窗口里的按钮模拟切层，真实鼠标和手柄需启用后使用。试按不会安装全局钩子或发出快捷键。系统保留的快捷键仍可能由 Windows 处理。
3. 关闭预览，点 **启用映射**。设置会保存在程序旁的 `layers.xml`。若只有一个桌面，先打开任务视图新建另一个桌面，再试左右切换。已经在最左侧时，向左切换不会有变化。
4. 点 **最小化到托盘** 可让程序在后台运行。双击托盘图标打开设置，右键可暂停或退出。点击窗口右上角的关闭按钮直接退出。锁屏或休眠时程序会暂停，回来后需要重新启用。

本程序没有数字签名。可运行 `Get-FileHash .\HHKB-Layers-Windows.zip -Algorithm SHA256`，与同一 Release 的校验文件比较，确认下载完整。请先确认公司允许使用自编程序和全局按键映射。若不允许，可先看下面的硬件方案。

## 1.3 新增应用与网页自动切层

例如，先用侧键 2 切到「文本编辑」，再切到 Workflowy 整理大纲，回到原窗口后就会恢复「文本编辑」。如果原先没有激活层，离开时就恢复普通输入。自动层之间可以连续切换，离开所有匹配范围时恢复最初的手动层，超时计时从剩余时间继续。若原来靠按住触发键进入，只有该键仍被按住才恢复。

![选择自动进入或仅在匹配时手动触发](docs/focus-rules.png)

1. **暂停映射**，选中左侧任意层，或点击「＋ 新建」并添加映射。
2. 打开右上方 **应用与网页**，选择「匹配后自动进入，离开后恢复原层」。自动进入不需要直达键，也不必加入循环。
3. 选择条件类型，输入内容，点击「添加」。可以用「选择 EXE」，也可点击「3 秒识别」后切到目标窗口，等几秒再回来检查识别结果。识别网页时请把焦点放在页面内，识别结果仅填写域名，如需指定页面可手动补充路径。
4. 点击「确定」，再点「启用映射」。从右下角浮窗确认自动层名称。需要打字时按 **Esc**，会在本次匹配期间保持普通输入，离开匹配范围再回来就会重新激活。也可以使用直达键临时进入。

| 匹配条件 | 示例 | 适用范围 |
| --- | --- | --- |
| 应用进程 | `Code.exe`、`EXCEL.EXE` | 按进程文件名匹配，忽略大小写，不区分安装目录 |
| 网页域名或路径 | `workflowy.com` | 包含该域名及其子域名，不会匹配 `notworkflowy.com` |
| 网页域名或路径 | `github.com/otrewyi191/hhkb-layers` | 该仓库和下属路径。路径区分大小写，忽略查询参数和 # 片段 |
| 标题包含 | `项目周报` | 标题中包含关键词的任意窗口，适合特定文档 |
| 标题完整片段 | `Workflowy` | 匹配「项目 - Workflowy - Chrome」中的独立片段 |

同层多个条件满足**任意一条**即可。不同层同时匹配时，依次优先匹配网页路径、域名、完整标题片段、标题关键词、进程名。同类取更长的条件，同分取左边列表中靠前的层。因此可以把 Chrome 设为通用浏览层，再给具体网站单独配层。建议网页层只添加网站条件，添加 `chrome.exe` 会扩大到所有 Chrome 窗口。

若希望沿用原来的操作方式，可选择「只在匹配时允许手动切层」，此时只有匹配的直达键或循环操作能进入。选「不限制，手动切层」会关闭识别并保留条件。空层会被跳过。**旧版 1.2 的「仅限 Workflowy」自动转换为手动限制模式**，如需自动进入，请手动切换模式。

**网页识别限制**　只有配置了网页规则时，程序才会在后台尝试通过 Windows UI Automation 读取前台支持的浏览器地址栏。已在 Chrome、Edge 的独立测试窗口验证地址栏识别，也会尝试 Firefox 和部分 Chromium 浏览器。切换标签页或页面时可能有短暂延迟。地址栏隐藏、正在输入网址、浏览器未提供控件或系统限制访问时，网址规则可能无法命中。可改用标题条件。标题和进程名均不能验证网站真实身份。

匹配在本机完成，无需浏览器扩展。程序不读取网页正文，不保存浏览历史。只在配置中保存主动添加的规则。使用标题识别时请检查内容，避免把项目名等敏感信息写进共享配置。

## Workflowy 大纲层

新预设匹配 `Workflowy.exe` 或 `workflowy.com` 时自动进入大纲层，不必按住按键。**开始输入正文前按 Esc**，以免字母触发整理操作。之后可按住鼠标侧键 1 临时操作，松开继续打字。该层独立于侧键 2 的循环。不要在中文输入法正在选词时切层。

| 左手键 | 对大纲的操作 | 发送给 Workflowy 的 Windows 默认键 |
| --- | --- | --- |
| W / S | 跳到上一个 / 下一个同级节点，跳过已展开的子项 | Ctrl + Alt + ↑ / ↓ |
| A / D | 减少 / 增加缩进，改变节点所属层级 | Shift + Tab / Tab |
| R / F | 把整个节点上移 / 下移 | Alt + Shift + ↑ / ↓ |
| Q / E | 返回上层页面 / 聚焦当前节点 | Alt + 逗号 / 句号 |
| Z / X | 在原页面折叠 / 展开子项 | Ctrl + ↑ / ↓ |
| C | 完成或取消完成 | Ctrl + Enter |
| V | 进入备注，自动退出按键层 | Shift + Enter |
| G | 跳到任意节点，自动退出按键层 | Ctrl + 分号 |
| T | 打开今天 | Alt + T |

**整理会议记录时**，用 W / S 找到要处理的事项，用 F 调整次序，按 D 把它放在上一项下面，再按 V 写备注。V 和 G 触发后会自动退层，方便立即输入文字。节点的上下移动和同级浏览是两组独立的操作，长按字母不会连续重排。保留原生 Enter 新建节点、Tab 缩进和 Ctrl + Z 撤销。未设置删除节点的单键映射。

**试按和调整**　在“试按键盘”里点“模拟进入 Workflowy 层”，然后按 W、R、V 等预览。模拟不检查当前窗口，也不发送快捷键。实际使用时，先在 Workflowy 按 Ctrl + / 确认当前快捷键。若自定义过热键或与浏览器冲突，暂停映射后点击对应键帽修改。打开“＋ 新建”也可以从“Workflowy 大纲”模板创建另一套方案。

**侧键 1**　在匹配范围内由本层占用，未匹配时保留原功能。如改为全局手动层，侧键 1 将在所有窗口生效，尤其要注意 Ctrl + Enter 在其他应用中的作用。

按键依据见 [Workflowy 官方 Windows 快捷键](https://community.workflowy.com/t/keyboard-shortcuts/1686)、[同级节点导航说明](https://community.workflowy.com/t/keyboard-shortcut-to-move-across-sibling-items/352) 和 [备注与缩进说明](https://community.workflowy.com/t/add-edit-and-format/1657)。

## 用一颗键循环切层

每次按下并松开侧键 2 后，直接按字母键即可。右下角的小浮窗显示当前层和序号，返回普通输入后自动消失。按住循环键不连跳。

| 顺序 | 适合的场景 | A / D | 其他键 |
| --- | --- | --- | --- |
| 1　桌面与导航 | 工作区之间来回切换 | 左 / 右虚拟桌面 | Q 任务视图，H J K L 方向键，空格打开开始菜单 |
| 2　文本编辑 | 看文档或写代码 | Home / End | W / S 上下翻页，H / L 按词跳转，C / V 复制粘贴 |
| 3　窗口管理 | 并排比对两份材料 | 窗口贴靠左 / 右 | W 最大化，S 还原或最小化，E 显示桌面 |
| 4　普通输入 | 写邮件或聊天 | 字母 A / D | 继续按侧键 2 回到第 1 层 |

**随时按 Esc 返回普通输入。** 预设在 15 秒没有执行映射后自动退出，打字前先确认浮窗已经消失。若更喜欢只在功能层间循环，可取消“末尾加入普通输入”，并按需选择“不自动退出”。

![自定义切换键与顺序](docs/cycle.png)

- **指定切换键**　暂停后打开 **循环设置**。可以分别指定“下一层”“上一层”，也可以只设一个方向。选择键盘键、鼠标侧键或手柄按钮。把两个方向都设为“未设置”可关闭循环并保留排序。若循环键原来用于直达某一层，确认后会取消该直达绑定。
- **选择层与排序**　勾选参与循环的层，选中某行后用“上移”“下移”调整。只有勾选且有内容的层会生效。可设置 15、30、60 秒无映射操作后返回普通输入，或关闭超时。此处的自动退出时间只影响循环进入的层。点“确定”返回，再点击“保存配置”或“启用映射”。
- **手动添加**　点 **＋ 新建**，填写名称，选择空白、复制当前层或预设模板。比如用“浏览器”模板让 A / D 切到上一个或下一个标签页，Q / E 后退或前进。勾选“加入循环末尾”后可以不设直达键。使用空白模板时，还要在键盘图上添加映射。
- **一键直达**　为常用层另设独立按键，可选择按住或单按模式。直达层也能参加循环，此时再按循环键会从该层所在位置继续。若当前层不在循环中，则下一层从首项开始，上一层从末项开始。按住直达键时若用循环键换了层，松开旧键不会退出新层。
- **冲突规则**　不同的切换键和直达键不能重用，也不能占用生效层里已作为映射来源的按键。循环键会取代原有键盘或鼠标按键功能，Ctrl、Alt、Shift、Win 先按下时保留原组合键。真实 Fn 若只由固件处理，请选其他按键。

![手动添加按键层](docs/new.png)

## 找回左侧 Win 键

以下只适用于 **HHKB Professional HYBRID / HYBRID Type-S 英文布局或相应无刻版**。如果左侧的 ◇ 位置现在是 Fn，先拍下原拨码，关闭键盘电源，再检查背面开关。

| 拨码 | 用途 |
| --- | --- |
| SW1 ON、SW2 OFF | 选择 Win 模式，此时 ◇ 是 Windows 键 |
| SW4 OFF | 让左 ◇ 保持 ◇ 的功能。ON 时左 ◇ 被改为 Fn |
| SW5 | ON 时互换 Alt 和 ◇ 的物理位置。若布局合适可保持原样 |

装回盖子再开机。若希望保留左 Fn，可以不动拨码，直接用软件层。该系列的 Fn 通常由键盘内部处理，系统往往只收到 Fn 组合产生的键码。用试按窗口先测试一个普通按键，再单按 Fn，若界面没有变化，请选其他触发键。日文布局、Studio 和其他型号应查阅各自的手册。[PFU 中文手册第 1 页](https://origin.pfultd.com/downloads/hhkb/manual/P3PC-6641-07ZH.pdf) · [微软关于 Fn 的说明](https://learn.microsoft.com/en-us/windows/powertoys/keyboard-manager)

## 内置 Tab 方案（没有 layers.xml 时）

| 操作 | 结果 | 发送的按键 |
| --- | --- | --- |
| 单按 Tab 后松开 | 普通 Tab | Tab |
| Tab + A / D | 上一个 / 下一个虚拟桌面 | Win + Ctrl + ← / → |
| Tab + Q | 任务视图 | Win + Tab |
| Tab + Space | 开始菜单 | 单按 Win |
| Tab + E / R | 文件资源管理器 / 运行 | Win + E / R |
| Tab + H / J / K / L | 左 / 下 / 上 / 右 | 对应的方向键 |

Windows 的虚拟桌面组合键用到 Win 和 Ctrl。Fn 只是键盘生成方向键的一种方式。[微软 Windows 快捷键说明](https://support.microsoft.com/zh-cn/accessibility/windows/keyboard-shortcuts-in-windows)

## 建立自己的层

- **改映射**　先暂停，选中左边的层。点击白色键帽添加，点击绿色键帽或下方的映射编辑、删除。选择常用操作，或勾选 Win、Ctrl、Alt、Shift 再选择目标键。功能键和 Backspace 可从“添加映射”中选择。键盘图按英文布局示意，实际以 Windows 收到的键码为准。
- **按住进入**　单独按下键盘触发键，在松开时发送一次原键。按住时立即进入该层，期间按过其他键就不会补发触发键。未映射键保持原功能。若习惯按着 Tab 连续跳转，或打字时常与后一个键重叠，建议将触发键换成不常用的键。
- **单按切换**　按一下进入，松手后可单按 A、D 等执行命令。再按触发键或按 Esc 退出。此模式会占用触发键的原功能。切换和按住两种模式均在 15 秒没有映射操作后退出。
- **更多层**　内置 Tab 方案的“文本编辑”层未指定直达键。可给它选择鼠标侧键 1，按住侧键时 A / D 变成 Home / End，Tab 层不受影响。最多 12 层，同时只激活一层，空层会跳过。
- **鼠标 / 手柄**　鼠标侧键 1 和 2 分别对应 XButton1 和 XButton2，配置后占用原来的后退或前进功能。手柄支持 XInput 槽位 0 的 LB、RB、Back 和左右摇杆按下。手柄只用于触发层，原始手柄事件仍会送往游戏。只在配置相应触发键后才监听鼠标侧键或查询手柄。
- **备份与恢复**　退出程序，把同目录的 `layers.xml` 改名留作备份，再次打开就会加载内置 Tab 布局。可从原始 1.3 压缩包取出 `layers.xml` 恢复 Workflowy 和三层循环。1.3 可读取旧配置，旧版不识别新的应用规则，请保留不同目录。

## 使用范围

- 映射适用于当前 Windows 会话中所有键盘，包括笔记本自带键盘。程序不会识别具体是哪一把键盘。需要 .NET Framework 4.8，无需驱动、安装程序或管理员权限。程序不设置开机启动，不写注册表，不联网，不记录按键历史。
- 先按住 Ctrl、Alt、Shift 或 Win 再按 Tab 时沿用系统快捷键。按住其他修饰键时暂停匹配新的层内动作。普通映射发出一次完整的按下和松开，方向键、Home、End、翻页和音量键支持跟随硬件连发。桌面切换不会因长按而连跳。
- 启用后使用 Windows 低级键盘钩子和 SendInput。系统安全界面、更高权限的程序、部分游戏、远程桌面或公司安全策略可能阻止映射。若 Windows 报告发送失败，程序会暂停。遇到冲突请暂停或退出。程序不支持驱动级设备屏蔽、模拟手柄或长时间按住目标修饰键。[微软键盘钩子说明](https://learn.microsoft.com/en-us/windows/win32/winmsg/lowlevelkeyboardproc) · [SendInput 权限说明](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-sendinput) · [XInput 手柄读取](https://learn.microsoft.com/en-us/windows/win32/api/xinput/nf-xinput-xinputgetstate)

## 从源码构建

在 Windows 上使用 PowerShell 和 .NET Framework 自带的 C# 编译器即可构建，无需还原 NuGet 包。

```powershell
git clone https://github.com/otrewyi191/hhkb-layers.git
Set-Location hhkb-layers
.\build.ps1 -Release
```

| 命令 | 输出 |
| --- | --- |
| `.\build.ps1` | 编译应用，输出到 `bin\1.3\HHKBLayers.exe` |
| `.\build.ps1 -Test` | 编译并执行离线检查，界面预览和示例配置生成在 `obj\` |
| `.\build.ps1 -Release` | 优化编译，执行全部检查，生成并逐项校验 `dist\HHKB-Layers-Windows.zip` 和同名 `.sha256` 文件 |

离线测试覆盖层切换、按键按下和松开顺序、前台匹配规则、配置读写和试按窗口。测试不安装全局钩子，不发送真实系统快捷键。实际键盘、鼠标、手柄和应用之间的交互仍需手动验证。发布包使用测试生成的默认预设 `obj\Workflowy.xml`，不会读取个人配置。

## 自动构建与发布

[Windows Release 工作流](.github/workflows/release.yml) 在每次分支推送、Pull Request 或手动运行时构建当前提交。Windows 构建任务完成后，会把便携包和 SHA-256 校验文件上传至 [Actions](https://github.com/otrewyi191/hhkb-layers/actions/workflows/release.yml)，保留 30 天。

推送到 `main` 时，独立发布任务会下载同一次构建的产物，复核 SHA-256，再创建指向该提交的 [GitHub Release](https://github.com/otrewyi191/hhkb-layers/releases)。标签为 `build-<提交 SHA 前 12 位>`。其他分支、PR 和手动运行只生成构建产物。构建或测试失败时不会发布。
