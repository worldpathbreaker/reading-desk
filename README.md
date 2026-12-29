<p align="center">
  <img src="docs/images/app-icon.png" width="80" height="80" alt="阅读桌面应用图标">
</p>

<h1 align="center">阅读桌面 ReadingDesk</h1>

轻量的 Windows 桌面阅读器，支持微信读书和本地 EPUB、TXT 离线阅读。可调节正文背景透明度和字体，支持窗口置顶、鼠标移出自动隐藏，以及可拖动的纯正文模式。

## 社区

欢迎到 LINUX DO 和其他开源爱好者交流。[LINUX DO 社区](https://linux.do/)

## 安装与运行

1. 使用 64 位 Windows，下载发行版中的 `ReadingDesk.exe`。仓库还没有发行版时，可按下文从源码构建。
2. 双击 EXE 即可运行。更换版本前先关闭旧版，同一时间只能运行一个实例。
3. 如果微信读书页提示缺少运行时，安装 **Microsoft Edge WebView2 Evergreen Runtime** 的 x64 版，然后重新打开程序。微信读书需要联网，已导入的本地书籍可以离线阅读。[Microsoft WebView2 官方下载](https://developer.microsoft.com/zh-cn/microsoft-edge/webview2/)

## 使用方法

### 微信读书

1. 切到「微信读书」，在打开的网页中按提示登录。

   ![阅读桌面内的微信读书首页，显示搜索框和导航按钮](docs/images/weread-home.jpg)

2. 从书架打开一本书。工具栏提供「后退」「首页」「刷新」，正文里的划线和书友想法可直接点击。
3. 在书籍正文页按 `F9` 或点小眼睛进入纯正文模式。单击划线仍会打开书友想法，按住正文拖动则会移动窗口。

#### 透明效果

在「窗口设置」里拖动「阅读区背景不透明度」。背景会随滑块逐渐透出桌面，正文文字保持不透明。

| 半透明背景 | 更低的背景不透明度 |
| --- | --- |
| <img src="docs/images/weread-translucent.jpg" width="305" alt="半透明阅读背景让壁纸的颜色隐约透出"> | <img src="docs/images/weread-transparent.jpg" width="305" alt="较低的不透明度下，壁纸更明显，顶部操作栏仍可见"> |

#### 纯正文模式

进入纯正文模式后，主操作栏和网页导航会收起。下面是开启透明背景后的阅读效果。

![微信读书纯正文模式，章节标题和正文显示在桌面壁纸上](docs/images/weread-focus.jpg)

### 本地小说

1. 首次切到「本地小说」时，点击「设置工作目录」。放在目录第一层的 EPUB 和 TXT 会自动加入书架。

2. 点「导入小说」可从其他位置选书。应用会把副本存到工作目录。用左侧书架下拉框切换书籍，长列表支持滚轮和滚动条。

   ![设置工作目录后，在本地小说页点击导入小说](docs/images/import.png)

3. 点击「目录」打开章节列表，选择章节即可跳转。

   ![西遊記阅读界面，左侧为目录和当前章节，右侧为正文](docs/images/contents.png)

4. 用滚轮阅读，或用窗口底部的翻页按钮、左右方向键翻页。下次打开会恢复阅读进度。大 TXT 可按段加载，支持最高 512 MiB。EPUB 按章节读取。
5. 纯正文模式下，按住正文即可移动窗口，单击正文不会出现插入光标。

书架菜单中的「工作目录」可更换目录。「复制并切换」会复制旧目录里的 EPUB 和 TXT 并保留已有阅读进度。「直接切换」会显示新目录的书籍，旧目录和其中的书籍仍可在切回后继续使用。

通过「管理书架」可以勾选多本小说，再统一选择「仅从书架移除」或「删除文件」。仅移除会保留书籍和阅读进度，可从书架菜单恢复。删除文件会永久删除工作目录中的文件和该书进度，从其他目录导入时保留原始文件。

点击「字体」可以调整字号和预览字体。内置思源宋体、思源黑体、霞鹜文楷、寒蝉活宋体和寒蝉正楷体。灰色的选项需要在 Windows 上另行安装。

![字体菜单，顶部是字号滑块，下方可以预览和选择字体](docs/images/font.png)

截图所用的《西遊記》原文来自 [Project Gutenberg](https://www.gutenberg.org/ebooks/23962)。

### 搜索本地小说

打开 TXT 或 EPUB 后，点击「搜索」或按 `Ctrl+F`。输入关键词后会自动搜索当前书籍，也可以按回车立即搜索。结果按正文顺序排列，每页最多显示 200 处，用列表上方的箭头继续查看。

- 单击结果跳转并高亮正文，按 `F3` / `Shift+F3` 查看下一处 / 上一处。窗口较窄时，选择结果会自动收起搜索面板。
- 点击「返回原阅读位置」或按 `Alt+←` 返回首次跳转前的位置。按 `Esc` 收起搜索面板。
- 搜索结果只在内存中保留当前书籍最近 8 页。点击「窗口设置 → 清除搜索缓存」可查看估算的缓存大小和阅读器进程的内存用量。确认后会停止搜索并清空关键词、匹配位置和摘要。书籍、阅读进度、返回位置、设置和微信登录状态都会保留。
- 换书或退出时自动释放搜索结果。阅读中的临时正文文件单独管理，关书后自动释放。清除缓存后，进程内存不一定立即下降。

### 窗口与外观

点击右上角的「窗口设置」可找到背景透明度、正文颜色和自动隐藏选项。

![窗口设置菜单，显示纯正文模式、移出隐藏、背景不透明度和正文颜色设置](docs/images/window-settings.png)

| 操作 | 用法 |
| --- | --- |
| 调节背景 | 打开「窗口设置」，拖动「阅读区背景不透明度」。范围为 0%–100%，调到 0% 时正文背景透出桌面，文字保持不透明。 |
| 调节文字 | 在「窗口设置」选择正文颜色，或拖动「正文颜色深浅」。 |
| 窗口置顶 | 点击主工具栏的「置顶」。 |
| 纯正文模式 | 打开一本书后按 `F9` 切换。按 `Esc` 或单击小眼睛恢复操作栏。按住小眼睛拖动窗口，拖动窗口边缘可调节大小。 |
| 最小化 | 在纯正文模式下，点小眼睛左侧的「−」最小化到任务栏。点任务栏图标即可回到纯正文模式。 |
| 移开鼠标时隐藏 | 在「窗口设置」开启「鼠标移出隐藏，移回显示」。鼠标回到窗口原来的位置时会重新显示。 |
| 快捷呼出 | 按 `Ctrl+Alt+R` 呼出阅读器。 |
| 切换阅读来源 | 按 `Ctrl+Tab` 在微信读书与本地小说之间切换。 |

## 从源码构建

项目使用 C# WinForms 和 .NET Framework。构建脚本使用 Windows 自带的 64 位 .NET Framework 编译器，首次构建需要联网从 NuGet 下载脚本指定版本的 WebView2 SDK。

在 **Windows PowerShell** 中打开本目录并执行下面的命令。

```powershell
.\Build.ps1
```

构建完成后，`ReadingDesk.exe` 会出现在当前目录。也可以通过 `-OutputName` 自定义文件名。

```powershell
.\Build.ps1 -OutputName 'ReadingDesk-Test.exe'
```

## 文件与数据

| 文件或目录 | 用途 |
| --- | --- |
| `Reader.cs` | 主窗口、阅读进度、窗口设置与 WebView2 集成 |
| `Books.cs`、`EpubLayout.cs` | EPUB、TXT 导入、章节与排版 |
| `ReaderSearch.cs` | 本地全文搜索、结果翻页与搜索缓存管理 |
| `ReadingChrome.cs`、`ReaderTheme.cs` | 纯正文窗口、拖动手势与界面控件 |
| `ReaderAppearance.js` | 微信读书网页的阅读样式 |
| `ReaderFonts.cs`、`assets/fonts/` | 本地字体、内置字体资源与对应许可证 |
| `Build.ps1` | 下载构建依赖并生成单文件 EXE |

阅读进度和偏好写入 `%LOCALAPPDATA%\ReadingDesk\settings.xml`，导入后的书籍副本位于所选工作目录。旧版默认将副本放在 `%LOCALAPPDATA%\ReadingDesk\books\`，升级后可选择该目录继续读取。WebView2 网页资料保存在应用数据目录的 `web\` 下。

## 发布到 GitHub

提交源码目录和 `assets/fonts/`。打包后，可把 `ReadingDesk.exe` 上传到 GitHub Releases 供下载。构建缓存和本地产物已在 `.gitignore` 中排除。[GitHub Releases 发布说明](https://docs.github.com/zh/repositories/releasing-projects-on-github/managing-releases-in-a-repository)

内置字体的许可文本位于 [assets/fonts](assets/fonts/)。项目代码采用 [Apache License 2.0](LICENSE)。
