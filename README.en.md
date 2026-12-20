# Zexian · 择线

[中文](README.md) · [Windows 2.1](https://github.com/309000545-byte/zexian/releases/tag/windows-v2.1.0) · [Android 1.0](https://github.com/309000545-byte/zexian/releases/tag/android-v1.0.0) · [Installation support](SUPPORT.md) · [Privacy](PRIVACY.md)

Zexian is a free, open-source client for Windows and Android. Choose one or more regions and it checks the latency and observed exit region of the matching servers. The app includes Mihomo and runs independently. Bring your own subscription. The interface is currently in Simplified Chinese.

## Choose your installer

| Platform | Release asset | Network coverage |
| --- | --- | --- |
| Windows 10 or 11, x64 with .NET Framework 4.8 | [Zexian-Windows-2.1.exe](https://github.com/309000545-byte/zexian/releases/download/windows-v2.1.0/Zexian-Windows-2.1.exe) | Apps that use the Windows system proxy, or apps configured to use the local HTTP/SOCKS5 port |
| Android 8 or later, ARM64, ARMv7 or x86_64 | [Zexian-Android-1.0.0.apk](https://github.com/309000545-byte/zexian/releases/download/android-v1.0.0/Zexian-Android-1.0.0.apk) | Android VPN service with optional app selection |

Check the file against the SHA-256 digest on the corresponding release page. See [download verification](SECURITY.md) for the Android signing certificate. The Windows build has no commercial code-signing certificate. Exit older Windows versions from the system tray before upgrading.

## Quick start

1. Open **订阅管理** (subscription manager). Enter your provider's HTTPS subscription URL or choose a local file. Use a Clash YAML document containing an inline `proxies` list, or a supported list of share links. A document containing only remote providers will not work.
2. Under **国家和地区** (countries and regions), select the regions you want. Tap **仅测速** (test only) to check candidates without changing network settings. Keep exit verification enabled on Windows.
3. Choose a routing policy and tap **连接并优选** (connect and select). Confirm the system VPN prompt on Android. To change regions or routing while connected, tap **断开连接** (disconnect) first.

| Control | Effect |
| --- | --- |
| 国内直连 | Traffic matching the included mainland China domain or IP rules, including .cn domains, uses the local connection. Other covered traffic uses a selected region. |
| 全局代理 | Send covered traffic through the selected regions, including mainland China destinations. |
| 应用范围 | On Android, choose all apps, selected apps only (仅代理选定应用), or exclude selected apps (排除选定应用). |
| 系统代理 | On Windows, turn this off to use the local port only. The default address is `127.0.0.1:17890`. |

For example, to proxy only a browser on Android, choose **仅代理选定应用**, select that browser and use **全局代理**. To let mainland China sites in the browser use the local network, switch to **国内直连**.

<p>
  <img src="docs/android.png" width="265" alt="Latency test with example servers">
  <img src="docs/android-connected.png" width="265" alt="Connected with split routing enabled">
</p>

## What to expect

- By default, the client retests candidates every five minutes and checks the current route about every 45 seconds. A 25 ms margin helps avoid frequent switches. If no candidates pass, the running client blocks requests that require a proxy and retries after 30 seconds.
- Rules may miss or misclassify destinations. The exit check is a point-in-time observation. Other services may see a different exit IP or determine location differently.
- Windows does not install a TUN driver. Android blocks unhandled IPv6 for apps included in the VPN. Apps outside the VPN use the device network. Device traffic may return to its previous route after the service stops, loses authorization or fails to start.
- Each device stores its own subscription using Windows DPAPI or Android Keystore. Updating a subscription contacts its provider. Network and exit checks contact Cloudflare and may contact Google. Mobile DNS may use third-party resolvers. Personal subscriptions are not bundled or synchronized.

## Get help or contribute

[Report an issue](https://github.com/309000545-byte/zexian/issues/new?template=bug.yml) or [ask about paid setup support](https://github.com/309000545-byte/zexian/issues/new?template=support.yml). Requests are public. Describe the platform, the expected behavior and the problem using fictional examples. Keep subscription URLs, credentials, QR codes, full logs, payment details and private contact information out of reports.

Voluntary [sponsorship](SUPPORT.md#自愿支持) supports maintenance and testing. It does not include proxy access or individual support. A setup inquiry is free. A paid engagement starts only after both parties agree on scope, price and timing.

The [Windows](windows/README.md) and [Android](android/README.md) build guides are in Chinese. Each release includes a corresponding source archive. See [GPL v3](LICENSE) and [third-party notices](THIRD_PARTY.md).
