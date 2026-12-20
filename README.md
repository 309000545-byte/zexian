# 择线 · Zexian　[![Sponsor · 赞助说明](docs/sponsor.svg)](SUPPORT.md#自愿支持)

**选定地区，自动测延迟、核验出口，优先使用通过检查的低延迟节点。**

[English guide](README.en.md)　·　[手机扫码打开安卓发布页](docs/android-download.png)　·　[版本记录](CHANGELOG.md)

Windows 和 Android 各自内置 Mihomo。导入自己的订阅即可使用，无需安装 Clash Verge。项目不提供节点、账号或订阅服务。

[Windows 2.1 下载](https://github.com/309000545-byte/zexian/releases/tag/windows-v2.1.0)　·　[Android 1.0 下载](https://github.com/309000545-byte/zexian/releases/tag/android-v1.0.0)　·　[安装与配置支持](SUPPORT.md)　·　[提交问题](https://github.com/309000545-byte/zexian/issues/new/choose)　·　[隐私说明](PRIVACY.md)

![Windows 版国内直连界面，数据为演示节点](docs/windows.png)

## 选择适合你的用法

| 想实现的效果 | 操作 |
| --- | --- |
| 国内网站直接打开，其他网站用日本节点 | 选「国内直连」，在国家和地区中只勾选日本 |
| 只使用美国或新加坡的节点 | 选「全局代理」，只勾选美国、新加坡 |
| 安卓只代理浏览器 | 打开「应用范围」，选「仅代理选定应用」，勾选浏览器 |
| Windows 只给一个软件用 | 关闭「系统代理」，在该软件填写 HTTP 或 SOCKS5 地址 `127.0.0.1:17890` |

两种分流模式都保留地区限制。选「国内直连」时，命中 .cn 后缀、本地中国大陆域名规则或已知大陆目标 IP 的请求走本机网络，其余请求只使用所选地区。规则可能误判或遗漏。更改模式、地区或应用前请断开连接。

## 三步开始

1. 从 [Releases](https://github.com/309000545-byte/zexian/releases) 下载对应的 EXE 或 APK，并核对随版本提供的 SHA-256。Windows 升级前请从托盘退出旧版。
2. 打开「订阅管理」，导入 HTTPS 地址或本机文件。支持内含 `proxies` 节点的 Clash YAML 和常见分享链接列表。只有远程 `proxy-providers` 的配置请先改用内联订阅。
3. 勾选地区，点「仅测速」查看结果，或点「连接并优选」。安卓首次连接需要系统 VPN 授权，一次只能使用一个 VPN。

默认每 5 分钟复测，每 45 秒检查当前线路。差距不超过 25 ms 时优先保留原线路。所有候选失效会阻断需要代理的请求，30 秒后重试，不会自动改选其他地区。出口检测只代表检测时的结果，无法保证不同网站或后续请求看到完全相同的出口。

| 平台 | 支持范围 | 连接方式 | 构建与说明 |
| --- | --- | --- | --- |
| Windows | Windows 10 / 11 x64，.NET Framework 4.8 | 系统代理或本机端口，仅覆盖遵循相应代理设置的应用 | [Windows 指南](windows/README.md) |
| Android | Android 8.0 起，ARM64、ARMv7、x86_64 | Android VpnService，可按应用选择范围 | [安卓指南](android/README.md) |

Windows 不安装 TUN 驱动。Android 连接期间，纳入 VPN 的 IPv6 流量默认阻断。手动断开、系统撤销 VPN 或强制终止程序后，系统网络可能恢复直连。请勿将客户端当作始终生效的防火墙。

<p>
  <img src="docs/android.png" width="285" alt="安卓客户端测速结果，演示节点通过美国出口核验">
  <img src="docs/android-connected.png" width="285" alt="安卓客户端已连接，国内直连和自动优选开启">
</p>

左图是「仅测速」，右图是「连接并优选」。截图来自 Android 9 模拟器，使用演示订阅。更多信息见[版本记录](CHANGELOG.md)与[安装包校验说明](SECURITY.md)。

## 参与和支持

软件与源码免费提供。欢迎反馈匿名化的复现步骤。需要一对一安装、应用分流或配置指导，可以[提交服务咨询](https://github.com/309000545-byte/zexian/issues/new?template=support.yml)。提交需求不会产生费用。

想支持测试和维护工作，可以查看[自愿赞助说明](SUPPORT.md#自愿支持)。赞助与一对一服务相互独立。

**公开 Issue 请勿粘贴订阅链接、节点、二维码、付款信息或完整日志。** 维护者不会索取订阅密码。

## 许可与上游

本项目按 [GNU GPL 第 3 版](LICENSE) 提供。Windows 使用 [Mihomo v1.19.35](https://github.com/MetaCubeX/mihomo/tree/v1.19.35) 官方发行包，Android 使用同版本源码的嵌入式构建。分流数据来自 [MetaCubeX/meta-rules-dat](https://github.com/MetaCubeX/meta-rules-dat/tree/65cb85b26572d5d803a17fb86fae9a17c3fa2c92/geo)。[第三方说明](THIRD_PARTY.md) 包含版本、来源和许可证。发布页随附相应源代码。择线独立维护，与上游项目无隶属关系。
