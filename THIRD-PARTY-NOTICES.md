# 第三方组件与许可声明

FoxesLauncher Desktop 自身新增的代码、文档与原创美术资源以 [MIT 许可证](LICENSE) 发布，Copyright (c) 2027 EndlessMC Organization。

本项目不包含、不复制 PCL2（Plain Craft Launcher 2）或任何 PCL 分支的源码、图片、音频、字体或其他资源。

以下列出直接依赖与随应用分发的第三方组件。完整依赖树以 `Directory.Packages.props`、各项目 `PackageReference` 与 NuGet 包内元数据为准。升级依赖时请同步更新本文件。

## 运行时依赖

| 组件 | 版本 | 许可 | 版权 / 项目 |
| --- | --- | --- | --- |
| [Avalonia](https://github.com/AvaloniaUI/Avalonia)（Avalonia、Avalonia.Desktop、Avalonia.Themes.Fluent2、Avalonia.Fonts.Inter 等） | 12.2.2 | MIT | Copyright (c) AvaloniaUI OÜ |
| [ProjBobcat](https://github.com/Corona-Studio/ProjBobcat) | 2.1.2 | MIT | Copyright (c) 2020 Corona Studio |
| [CommunityToolkit.Mvvm](https://github.com/CommunityToolkit/dotnet) | 8.4.2 | MIT | Copyright © .NET Foundation and Contributors |
| [.NET Runtime / Microsoft.Extensions.*](https://github.com/dotnet/runtime) | 10.x | MIT | Copyright (c) .NET Foundation and Contributors |
| [Serilog](https://github.com/serilog/serilog) | 4.4.2 | Apache-2.0 | Copyright (c) Serilog Contributors |
| [Serilog.Extensions.Hosting](https://github.com/serilog/serilog-extensions-hosting) | 10.0.0 | Apache-2.0 | Copyright (c) Serilog Contributors |
| [Serilog.Sinks.File](https://github.com/serilog/serilog-sinks-file) | 8.0.0 | Apache-2.0 | Copyright (c) Serilog Contributors |
| [Serilog.Sinks.Debug](https://github.com/serilog/serilog-sinks-debug) | 3.0.1 | Apache-2.0 | Copyright (c) Serilog Contributors |

NuGet 运行时依赖还会带入以下传递包（不直接出现在项目文件中）：DnsClient（MIT，Copyright (c) 2014-2024 Jason Woods）、Microsoft.IO.RecyclableMemoryStream（MIT，Microsoft Corporation）、SharpJsonRepair（MIT）、System.Management / System.Diagnostics.PerformanceCounter（MIT，.NET Foundation）、Microsoft.Windows.CsWin32（MIT，Microsoft Corporation，仅 ProjBobcat 构建期）。这些组件的许可与版权声明保留在对应 NuGet 包中。

## 开发与测试依赖（不随应用分发）

| 组件 | 版本 | 许可 | 版权 / 项目 |
| --- | --- | --- | --- |
| [xUnit.net v3](https://github.com/xunit/xunit)（xunit.v3、xunit.runner.visualstudio） | 3.2.2 / 3.1.5 | Apache-2.0 | Copyright (c) .NET Foundation and Contributors |
| [Microsoft.NET.Test.Sdk](https://github.com/microsoft/vstest) | 18.13.0 | MIT | Copyright (c) Microsoft Corporation |

## 图标与品牌资源

- 界面图标的 SVG 路径来自 [Lucide](https://lucide.dev/)（ISC License；其中部分图标源自 Feather，MIT License）。图标名称与完整许可见 [LICENSES/Lucide.txt](LICENSES/Lucide.txt)。
  - 本项目使用的图标包括：house、layers、settings、play、folder、refresh-cw、coffee、package、terminal、info、triangle-alert、check、rotate-ccw、sparkles、save 等（部分经过尺寸/描边调整，未改变图形）。
- `src/FoxesLauncher.Desktop/Assets/fox-logo.png`、`fox.ico` 与 `docs/assets/foxes-logo.svg` 为 FoxesLauncher 项目原创的狐狸标志，以项目 MIT 许可发布；不来自 PCL2 或上述第三方组件。
- 字体文件不随本项目分发。运行时会尝试使用系统已安装的 Inter（由 Avalonia.Fonts.Inter 提供）、Microsoft YaHei UI、PingFang SC、Noto Sans CJK 等；这些字体的许可由各自权利人提供。

## 许可全文

### MIT License

以下文字适用于上表中标注为 MIT 的组件。各组件版权归其各自版权持有人所有（见上表）。

```text
MIT License

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
```

### Apache License 2.0

适用于 Serilog 系列组件与 xUnit.net。许可全文见 [LICENSES/Apache-2.0.txt](LICENSES/Apache-2.0.txt)。相关组件不附带额外的 NOTICE 文件。

### ISC License（Lucide）

```text
ISC License

Copyright (c) 2026 Lucide Icons and Contributors

Permission to use, copy, modify, and/or distribute this software for any
purpose with or without fee is hereby granted, provided that the above
copyright notice and this permission notice appear in all copies.

THE SOFTWARE IS PROVIDED "AS IS" AND THE AUTHOR DISCLAIMS ALL WARRANTIES
WITH REGARD TO THIS SOFTWARE INCLUDING ALL IMPLIED WARRANTIES OF
MERCHANTABILITY AND FITNESS. IN NO EVENT SHALL THE AUTHOR BE LIABLE FOR
ANY SPECIAL, DIRECT, INDIRECT, OR CONSEQUENTIAL DAMAGES OR ANY DAMAGES
WHATSOEVER RESULTING FROM LOSS OF USE, DATA OR PROFITS, WHETHER IN AN
ACTION OF CONTRACT, NEGLIGENCE OR OTHER TORTIOUS ACTION, ARISING OUT OF
OR IN CONNECTION WITH THE USE OR PERFORMANCE OF THIS SOFTWARE.
```

Lucide 中源自 Feather 的图标同时适用 Cole Bemis 的 MIT 许可；完整列表与许可全文见 [LICENSES/Lucide.txt](LICENSES/Lucide.txt)。

## 上游与致谢

- [Plain Craft Launcher 2 (PCL2)](https://github.com/Meloong-Git/PCL)：仅作为功能与交互方向的参考。本项目不是 PCL 的衍生作品，未使用其源码或资源。
- [ProjBobcat](https://github.com/Corona-Studio/ProjBobcat)：启动核心；其 README、Wiki 与源码为本项目的集成提供了依据。
- [Avalonia](https://avaloniaui.net/) 社区与文档。

如发现遗漏或署名不当，请通过仓库 Issue 指出，我们会尽快修正。
