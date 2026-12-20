# 依赖与许可

| 组件 | 版本与来源 | 许可或使用范围 |
| --- | --- | --- |
| [Mihomo](https://github.com/MetaCubeX/mihomo/releases/tag/v1.19.35) | 1.19.35，用作独立进程。Windows 使用 compatible 发行二进制，Android 通过上游 with_gvisor 和 cmfa 标签从源码编译 | [GPL v3](windows/lib/Mihomo.LICENSE.txt)，[对应上游源码](https://github.com/MetaCubeX/mihomo/tree/v1.19.35) |
| [meta-rules-dat](https://github.com/MetaCubeX/meta-rules-dat/tree/65cb85b26572d5d803a17fb86fae9a17c3fa2c92/geo) | 仅使用 CN 域名和 IP 规则，见[文件摘要](windows/lib/ROUTING.md) | 上游采用 GPL v3，文本版本随附于 windows/lib |
| [YamlDotNet](https://www.nuget.org/packages/YamlDotNet/16.3.0) | 16.3.0，Windows 使用 net47 | [MIT](windows/lib/YamlDotNet.LICENSE.txt) |
| [SnakeYAML](https://central.sonatype.com/artifact/org.yaml/snakeyaml/2.5) | 2.5，Android 使用安全构造器和结构限制 | [Apache 2.0](android/assets/Apache-2.0.txt) |
| [JSON-java](https://github.com/stleary/JSON-java) | 20250517，仅 JVM 单元测试 | 安卓设备使用系统 org.json，未打包此测试依赖 |

Windows 的 Restore.ps1 和 Android 的 build.py 固定上游版本及校验值。源码归档附带内核的对应源代码，具体构建入口见两个平台的 README。移动端原生启动适配代码为本项目编写，见 android/native/launch.c。

Android 发行版的源码包包含原始 Mihomo 源码、SnakeYAML 源码与额外的离线依赖归档。Go 依赖按原仓库的 go.mod、go.sum 使用 go mod vendor 导出，保留对应的 modules.txt 和上游许可文件，省略只用于 Windows 的四个 wintun.dll。构建脚本校验归档 SHA-256。
