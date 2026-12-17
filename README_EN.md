# LitePrint

[简体中文](README.md) · [Usage guide (Chinese)](docs/使用指南.md) · [Build instructions (Chinese)](docs/技术说明.md)

Place two receipts or labels on one portrait A4 sheet. Drop a PDF, JPEG or PNG into either frame, or paste a screenshot. Resize, rotate, crop and annotate each frame independently. Selecting the bottom frame alone leaves the top half blank. Editing is local and leaves source files unchanged.

![LitePrint showing two frames on an A4 sheet](docs/preview.png)

## v0.2.3 pre-release

Choose the matching asset under Releases, extract the entire archive and run `LitePrint.exe`. Both packages include the runtime. The interface is in Chinese.

| System | Archive |
| --- | --- |
| Windows 10 / 11 x64 with .NET 10 support | `LitePrint-0.2.3-win-x64-green.zip` |
| Windows 7 SP1 x64 (Legacy) | `LitePrint-0.2.3-win7-x64-green.zip` |

Windows 7 and .NET 6 are out of support. Legacy is experimental and awaits verification on Windows 7 hardware. Prefer the main build on a supported system. Only open trusted documents.

## First output

1. Drag a file into a frame. For a multi-page PDF, select one page.
2. Check the size in millimetres under 属性 (Properties), especially for screenshots. Inspect 最终预览 (Final preview).
3. Press `Ctrl+S` to export a PDF or `Ctrl+P` to review the printer, range and copies. Select 确认打印 to submit.

Queue submission does not guarantee physical output. Test on plain paper first. Physical accuracy, barcode scanning and disconnected printing await verification. Export before closing. The app remembers preferences but does not restore the workspace.

[Verification notes (Chinese)](docs/验收.md) · [Changes](CHANGELOG.md) · [Contributing](CONTRIBUTING.md) · [Security](SECURITY.md) · [MIT](LICENSE)
