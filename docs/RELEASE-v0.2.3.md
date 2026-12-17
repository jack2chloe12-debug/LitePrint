# 轻印 LitePrint v0.2.3 · 首个公开预发布版

在 Windows 本地将 PDF、图片和截图排到一张 A4 上，分别调整上下两框，添加备注，再打印或导出。

## 下载与运行

- Windows 10 / 11 x64（需支持 .NET 10）推荐 `LitePrint-0.2.3-win-x64-green.zip`。
- Windows 7 SP1 x64 仅供兼容测试，使用 `LitePrint-0.2.3-win7-x64-green.zip`。Windows 7 和 .NET 6 已停止支持，勿打开不可信文件。
- 使用 PowerShell 的 `Get-FileHash -Algorithm SHA256 文件名` 对照 `SHA256SUMS.txt`。完整解压，双击 `LitePrint.exe`。本次构建未做代码签名。

## 本版变化

- 只输出一框后，关闭时仍会提醒另一框未输出的修改。选择“导出全部 PDF 后关闭”将包含两框。
- 照片从解码后的像素生成 PNG，避免将原 JPEG 的 EXIF、注释和文件尾直接带进 PDF，文件可能变大。请勿把裁剪或遮挡当作隐私擦除。
- 随包提供使用指南、MIT 许可证和第三方声明。

## 验证范围

Windows 本地 Release 构建通过，116 项自动化测试全部通过。实体打印、尺寸和扫码、完全断网操作、Win7 真机及部分界面交互仍待验证。请先用合成样本试印，反馈时勿上传真实票据和个人设置。
