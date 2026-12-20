# 择线 Android

适用于 Android 8.0 及以上，通用 APK 包含 arm64-v8a、armeabi-v7a 和 x86_64 的 Mihomo 核心。最低 API 26，目标 API 36。无需 root 和其他代理客户端。

## 使用

1. 从[正式发布页](https://github.com/309000545-byte/zexian/releases/tag/android-v1.0.0)选择 APK，核对校验值后安装。不要从陌生站点下载二次打包版本。
2. 打开「订阅管理」，输入 HTTPS 订阅地址，或从设备选择带有内联 proxies 的 YAML 文件或常用分享链接列表。可在这里手动刷新在线订阅。服务商只提供 HTTP 时，建议取得可信的本地文件。
3. 勾选一个或多个地区。点「仅测速」可以在不接管应用流量时，检测延迟并通过 HTTPS 核验实际出口。未识别、跨地区冲突、出口检测失败的节点不参与自动连接。
4. 「国内直连」让匹配本地域名、.cn 后缀或已知中国大陆目标 IP 的请求使用本机出口，其他目标仅走所选地区。「全局代理」让进入 VPN 的应用流量统一走所选地区。
5. 「应用范围」可选全部应用、仅代理选定应用或排除选定应用。列表显示能从桌面启动的应用。系统服务、共享 UID 和厂商定制可能影响覆盖范围。选择名单模式时必须选择至少一个应用。
6. 点「连接并优选」，按系统提示同意 VPN。可在应用或通知栏断开。模式、地区和应用名单在连接期间锁定。切换前先断开。

手机和电脑的订阅独立保存，Windows 用户的加密数据不会随安装包传输。内核通过标准输入接收重新生成的配置，移动端不运行订阅附带的脚本和控制器。应用内通过私有目录中的 Unix 域套接字操作代理内核，并校验客户端 UID 和子进程 PID。

## 注意事项

- 仅支持含内联节点的配置和部分常见 URI 形式。复杂插件、依赖外部文件或代理链的配置可能无法导入。单份订阅上限 6 MB，最多 1200 个候选节点。
- 自动复测和订阅更新是两项操作。安卓在连接时自动检测并优选，订阅内容需要在断开后手动更新。可在设置中更改复测间隔和切换阈值。
- 全部候选失败时保留系统 VPN 并阻断代理请求，30 秒后重试。不同应用或不同目标站点可能看到不同的出口。出口核验结果是当次观测。
- VPN 生效期间不放行未处理的 IPv6 流量。应用自身的订阅、节点连接和必要的引导解析不进入自身 VPN。系统撤销授权、终止应用、主动断开或初始启动失败时，设备可能恢复直连。当前不支持 Android 始终开启 VPN。
- 应用使用 Android Keystore 加密存储。卸载后需重新导入。请阅读 [隐私说明](../PRIVACY.md)。

## 从源码构建

准备 Python 3.11 或更高版本、JDK 21、Go 1.26.12、Android SDK Platform 36、Build Tools 36.0.0 和 NDK r28c（28.2.13676358）。配置 JAVA_HOME 和 ANDROID_SDK_ROOT 后在 android 目录执行。确保 Go 可从 PATH 调用。

```sh
python tests/test.py
python build.py
```

未指定密钥时输出未签名 APK。可用 `--abi arm64-v8a` 只打包一个架构。脚本会下载并校验指定版本的 Mihomo 源码和 SnakeYAML，已在 deps 下有对应文件时直接校验复用。Go 会按 go.mod 和 go.sum 下载所需模块。单元测试另需 JSON-java，仅用于模拟系统 org.json。

GitHub Release 中的 `Zexian-Android-1.0.0-Source.zip` 还在 `android/deps` 附带依赖、Mihomo 源码与 Android 所需的 Go 依赖源码。备齐上面的工具链后，在解压后的 android 目录内可用 `python build.py --offline` 离线构建。Windows 建议使用较短的解压路径。生成的 APK 需要自行签名。发布版本使用 Go 模块模式构建，离线模式使用相同版本的 vendor 目录，生成的原生二进制摘要可能不同。

Android 采用上游源码内置的构建标签 `with_gvisor,cmfa`，见 nativecore.py。应用通过 VpnService 配置应用范围和路由，向内核传入文件描述符 3。通用 Android 命令行内核会尝试读取受限的系统应用清单，不能直接替换这里的嵌入式构建。

使用自行保管的 PKCS12 签名密钥，通过进程环境变量 ZX_KEY_PASS 提供口令，密钥与证书库使用同一口令。不要把密钥、口令或本机数据提交到仓库。

```sh
python build.py --key /secure/path/my-signing-key.p12 --alias zexian --output build/Zexian.apk
```

构建步骤包括 aapt2、javac、D8、clang、zipalign、apksigner 签名及验证。源码包里的 upstream 目录另附 SnakeYAML 源码，Git 仓库中另见 [第三方许可](../THIRD_PARTY.md)。
