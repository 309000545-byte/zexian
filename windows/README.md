# 择线独立版 2.1

Windows x64 桌面代理工具。主程序使用 WPF / .NET Framework 4.8，发布时只有一个 EXE。首次使用会从内嵌的已校验发行包解压官方 Mihomo 到当前用户的本地应用数据目录。无需安装或启动 Clash Verge。可选的本机迁移操作只读一次当前订阅，不读取控制密钥，也不把旧软件的全局规则带入新内核。

## 使用

- 先从系统托盘退出旧版。两个版本使用同一份 Windows 用户加密订阅。新用户默认开启「国内直连」，从旧版升级时保留原有全局行为，可在主界面顶部切换。连接中请先断开再切换。
- 「国内直连」模式让 .cn 后缀、命中国内域名表或已知中国大陆目标 IP 的请求直连，剩余流量进入所选地区代理组。不会为了查表主动解析未匹配的域名。规则存在漏判或误判的可能。详见 [规则来源](lib/ROUTING.md)。
- 「全局代理」模式让送至择线端口的流量统一使用所选地区节点。两种模式都只约束使用本软件代理端口的应用。

- 已加密导入过的用户无需再次输入地址。要更换来源，先断开，进入「订阅管理」，粘贴链接、选择本地文件或读取本机现有 Clash Verge 订阅。导入前会校验节点配置。只保留一份当前订阅。
- 选择地区后可以先「仅测速」。只测试所选地区，不接管系统代理。点击「连接并优选」并确认后开始连接。60 秒内，选区、订阅和核验要求相同的完成结果可以直接采用。
- 默认开启「系统代理」。设置范围是当前用户的 Windows 默认 LAN 连接。也可以取消勾选，只开 127.0.0.1 的 HTTP / SOCKS5 混合端口，默认 17890。端口可以在偏好设置中修改。
- 没有通过条件的节点时，内核保持 REJECT，30 秒后复测。每 45 秒检查当前节点的连通性。定期复测可选 1、3、5、10、15、30、60 分钟。默认新节点的延迟改善超过 25 ms 才切换。当前节点失效时立即重选。
- 连接中点关闭默认收进系统托盘。断开后会尝试恢复原系统代理，其他程序已经改动的代理不会被抢回。退出后不再提供持续保护。勾选「下次打开择线时自动连接所选地区」只影响下一次手动打开程序，手动断开会取消该选项。程序不写入 Windows 开机启动项。

## 本地数据和边界

- %LOCALAPPDATA%\ZexianSolo\subscription.dat 只保存规范化的节点、订阅地址和更新时间等信息。settings.dat 保存选区等偏好。proxy-restore.dat 用于系统代理恢复。上述文件均由当前 Windows 用户的 DPAPI 加密。它们不包含在发布包中，请勿向他人分享。换电脑需重新导入。
- 连接时只把所选地区的节点送入运行内核。名字映射为内部编号。内核通过标准输入读取最小配置，命令行、用户日志和临时 YAML 均不包含节点密码。引擎仅接受随机本机管道上的控制请求，程序核对服务器进程 ID 和本机监听端口的所有者。临时工作目录位于 sessions，程序关闭对应内核后尝试清理缓存。
- 唯一面向用户的入口绑定 127.0.0.1。实际路由绑定到仅含 REJECT 和选区内节点的手动选择组。验证时最多使用 6 条需要随机口令的本机测试通道，和用户流量的选择组分开。没有可用节点时，需要代理的请求保持阻断，国内直连规则可继续匹配。
- 延迟由单节点 HTTPS 204 请求测量。默认使用 cp.cloudflare.com，失败时尝试 www.gstatic.com。出口由 https://www.cloudflare.com/cdn-cgi/trace 或 https://one.one.one.one/cdn-cgi/trace 的 loc 字段判定。核验失败、冲突或名称不明确时排除。关闭核验后只看名称。站点会看到检测请求的代理出口 IP，无法用一次检测证明其他网站和后续连接也具有同一出口。
- 支持标准 Clash / Mihomo 直接内联节点，以及若干常见 Base64 或逐行分享链接。部分带插件的 URI、依赖本地证书路径或代理链的节点、仅通过远程 proxy-providers 引用的 YAML 需要改用内联版订阅。导入配置不会运行服务商的脚本、TUN、外部监听、系统路由或规则更新。
- 未连接时直接向订阅服务器请求更新。已连接时按当前分流模式请求，处于阻断状态时不改走直连。开启每日更新只对 HTTPS 地址生效。HTTP 明文链接不推荐。没有第三方订阅转换服务。
- 该程序不安装网络驱动或系统服务，不接管绕过 Windows 代理的应用。它不是全设备防火墙。除自身代理端口外，不对电脑的其他连接作限制。进程意外退出后，独立恢复进程会在有权恢复时尝试还原原代理。若程序被强制全量结束，下一次启动也会检查未完成的恢复。

## 从源码构建

在 Windows 10/11 的 64 位 PowerShell 中打开本目录。需要系统的 .NET Framework 4.8 及其 C# 编译器。从 Git 仓库构建时，先运行 Restore.ps1 下载并校验两项上游依赖。Releases 的完整 Windows 源码包已附带二进制依赖，可以直接使用 Build.ps1。

    .\Build.ps1
    .\Build.ps1 -TestBuild
    .\bin\ZexianSolo.Tests.exe --ui --engine

正式版默认输出 bin\ZexianSolo.exe，可自由改名。离屏界面测试图和隔离测试目录位于测试程序旁的 qa 目录。--engine 使用完全独立的回环测试数据和模拟的 Windows 设置，覆盖端口冲突、无可用节点、恢复及外部软件改动。若已在当前 Windows 账户导入有美国节点的订阅，可单独对真实线路运行以下检查，产生少量测速流量。

    .\bin\ZexianSolo.Tests.exe --live --timer

以上真实检查只使用独立临时端口，不会更改实际 Windows 代理设置。入口仅编入测试版本。

## 代码结构

- Dashboard.cs 与 Main.xaml 为桌面窗口和托盘。Coordinator.cs 串行调度导入、连接、复测、重试和恢复。
- Subscription.cs 和 Links.cs 做受限解析、加密存储和订阅更新。Regions.cs 处理地区和选择策略。
- Engine.cs 使用 [Mihomo 控制接口](https://wiki.metacubex.one/api/) 和 [固定出站监听器](https://wiki.metacubex.one/config/inbound/listeners/)。Transport.cs 处理本机通信。Verifier.cs 负责受控进程和经代理的 HTTPS 出口检查。
- WindowsProxy.cs 使用 [Windows 每连接代理选项](https://learn.microsoft.com/en-us/windows/win32/api/wininet/ns-wininet-internet_per_conn_optionw) 及恢复记录。Program.cs 的 --watch 参数只服务于恢复当前用户这一次代理设置的监护进程。

## 第三方组件

- 自带内核为 [MetaCubeX / Mihomo v1.19.35 官方发行](https://github.com/MetaCubeX/mihomo/releases/tag/v1.19.35) 的未修改 windows-amd64-compatible 版本。以单独的子进程运行。GPL v3 许可文本在 lib\Mihomo.LICENSE.txt。正式发布的完整源码包中，正式发布的完整源码包中，对应上游源代码归档在 upstream\mihomo-v1.19.35-source.zip，原始仓库与构建说明见 [固定版本源码](https://github.com/MetaCubeX/mihomo/tree/v1.19.35)。
- 官方 ZIP 的 SHA-256 为 ef7dd4dfd66a3c0f89325b6a69a946ca0962f5419c2e35df70d64647cde5dc6a。解压后的核心 EXE 为 c9fd94ddd922bbf0151d046f3b3db4f4be02da9f8bfc32cf288acde0cd507f27。构建时校验归档，启动代理进程前校验核心文件。
- [YamlDotNet 16.3.0](https://www.nuget.org/packages/YamlDotNet/16.3.0) 使用 net47 程序集，MIT 许可文本在 lib\YamlDotNet.LICENSE.txt。两个第三方许可都随 EXE 内嵌。
