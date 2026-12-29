# QuickLook · SAI / SAI2 预览

简体中文 ｜ [English](README.en.md)

在 Windows 资源管理器中选中 `.sai` 或 `.sai2` 文件，按 <kbd>空格</kbd> 就能看图。想看笔触，滚轮放大。想分享画面，直接复制图像或另存为 PNG。

**[下载插件 v1.2.0](https://github.com/FinderBGG/QuickLook.Plugin.Sai2/releases/download/v1.2.0/QuickLook.Plugin.Sai2-1.2.0.qlplugin)**　·　[所有版本](https://github.com/FinderBGG/QuickLook.Plugin.Sai2/releases)　·　[获取 QuickLook](https://github.com/QL-Win/QuickLook/releases/latest)

适用于 **Windows x64**，已在 QuickLook 4.5.0 上测试。

## 安装或更新

1. 确认 [QuickLook](https://github.com/QL-Win/QuickLook) 已启动。下载上面的 **`.qlplugin`** 文件，保持原样，无需解压。
2. 在资源管理器中选中下载的文件，按 <kbd>空格</kbd>，点击 **Install（安装）**。
3. 按提示重启 QuickLook。选中一幅 SAI 画布，按 <kbd>空格</kbd> 打开预览，再按一次关闭。

从旧版更新也按以上步骤操作。若下载到了 `Source code (zip)`，请回到 [Releases](https://github.com/FinderBGG/QuickLook.Plugin.Sai2/releases/latest)，在 **Assets** 中选择以 `.qlplugin` 结尾的文件。

## 看图时怎么操作

| 想做什么 | 操作 |
| --- | --- |
| 放大看笔触 | 滚动鼠标滚轮。大画布先显示全图，停下后会补清当前区域。 |
| 查看其他位置 | 放大后按住鼠标左键拖动。 |
| 回到完整画面 | 双击画布，画面会重新适应窗口。 |
| 复制或保存 | 点右上角的复制或保存按钮。等到提示完成后再关闭预览。 |
| 确认导出尺寸 | 点右上角的详情按钮，查看「画布」「预览」和「PNG」的像素尺寸。 |
| 查看透明边缘 | 点主题按钮，在深浅两种棋盘格背景之间切换。 |
| 切换语言 | 点右上角的 **EN** 切到英语，点 **中** 切回简体中文。插件会记住选择。 |

首次使用时，中文系统默认显示简体中文，其他语言默认显示英语。切换只对这个插件生效。

## 预览和原画一样清晰吗？

**SAI2**　如果文件中保存了可读取的完整合成图，即使窗口里显示的是缩小的总览，也能按画布原尺寸保存 PNG。复制超大图需要更多内存，建议优先保存 PNG。

**旧版 SAI**　含剪贴、蒙版、线稿或特殊混合模式的画布可能使用文件内嵌的缩略图，或标明「近似合成」。若只取得缩略图，复制和保存也使用缩略图的分辨率。交付作品前建议用 PaintTool SAI 核对效果。

**提示文件被占用？** 等画布保存完成，点「重新读取」。仍无法预览时，可[反馈问题](https://github.com/FinderBGG/QuickLook.Plugin.Sai2/issues/new)，附上文件类型、画布尺寸、QuickLook 版本和错误提示即可，无需上传原画。

## 致谢

特别感谢 [Wunkolo](https://github.com/Wunkolo) 开发并开源 [SaiThumbs](https://github.com/Wunkolo/SaiThumbs) 和 [libsai](https://github.com/Wunkolo/libsai)。本插件内置了 SaiThumbs 组件，用于快速读取 SAI2 缩略图，并在无法读取完整合成图时尝试显示缩略图。使用 QuickLook 的空格预览功能无需额外安装。

**想在文件夹里一眼找到画稿？** 推荐从作者的 itch.io 页面[下载并安装 SaiThumbs](https://wunkolo.itch.io/saithumbs)。这款免费的 Windows 扩展能让文件资源管理器直接显示 `.sai` 和 `.sai2` 文件的缩略图。使用 Windows x64 时，请选择 `SaiThumbs-x64.zip`，按下载页的说明安装。

感谢 [QuickLook](https://github.com/QL-Win/QuickLook) 团队提供 Windows 文件预览工具。

[第三方许可](THIRD-PARTY-NOTICES.txt) · [构建与测试](BUILD.md)
