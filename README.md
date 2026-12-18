# 轻印 LitePrint · 财务票据排版与打印

[English](README_EN.md) · [使用指南](docs/使用指南.md) · [技术说明](docs/技术说明.md) · [验收记录](docs/验收.md)

财务报销时，把两张电子发票排在同一张 A4 上，也可以把发票和付款截图上下排列。轻印支持 PDF、JPG、PNG 和剪贴板截图。上下两框可以分别缩放、旋转、裁剪和加备注，票据在本机处理，无需上传。

**[下载 Windows 10 / 11 x64 绿色版](https://github.com/jack2chloe12-debug/LitePrint/releases/download/v0.2.3/LitePrint-0.2.3-win-x64-green.zip)** · [全部版本和校验值](https://github.com/jack2chloe12-debug/LitePrint/releases)

![轻印的 A4 上下双联工作区](docs/preview.png)

## v0.2.3 预发布

在 Releases 的预发布附件中按系统选包。两个版本都自带运行时，请完整解压，再双击 `LitePrint.exe`。

| 系统 | 压缩包 |
| --- | --- |
| Windows 10 / 11 x64（需支持 .NET 10） | `LitePrint-0.2.3-win-x64-green.zip` |
| Windows 7 SP1 x64（Legacy） | `LitePrint-0.2.3-win7-x64-green.zip` |

**Legacy 仅供兼容测试。** Windows 7 和 .NET 6 均已结束支持，尚待 Win7 真机验收。请优先使用受支持的系统和主版，只打开可信文件。

## 第一次打印

1. 拖入票据，多页 PDF 选择其中一页。
2. 在“属性”中核对毫米尺寸，尤其是截图。切到“最终预览”，核对范围、方向和边缘。
3. 按 `Ctrl+S` 导出，或按 `Ctrl+P` 核对打印机和份数，点击“确认打印”。

**提交到打印队列不代表纸张已经印出。** 实体尺寸、扫码和断网打印仍待验收。先用测试纸试印。退出后不恢复票据和备注，请先导出需要留存的结果。

[变更记录](CHANGELOG.md) · [参与贡献](CONTRIBUTING.md) · [安全反馈](SECURITY.md) · [MIT 许可证](LICENSE)
