# 安全反馈

请勿在公开问题中上传订阅 URL、二维码、节点内容、账户、代理出口 IP 或未脱敏的日志。若已泄露，请尽快在原服务商处重置链接。客户端维护者无法代为吊销订阅。

报告与本项目有关的安全问题时，请优先使用仓库 Security 页面中的私密报告功能（若已启用）。只提供最小复现步骤和虚构数据。普通安装疑问请使用[支持表单](https://github.com/309000545-byte/zexian/issues/new?template=support.yml)。

## 验证下载

请从本仓库的 [Releases](https://github.com/309000545-byte/zexian/releases) 获取程序和校验文件。Windows PowerShell 可以使用以下命令检查文件摘要，确认其与对应版本的 SHA256SUMS.txt 一致。

```powershell
Get-FileHash -Algorithm SHA256 -LiteralPath .\Zexian-Windows-2.1.exe
```

Android 正式版的签名证书 SHA-256 指纹如下。后续覆盖安装应使用相同证书。

```
F5:47:2A:4B:04:51:89:B1:0E:CE:B5:71:F0:1F:D6:0B:EB:50:9C:B0:E5:EA:EF:FD:72:C0:8C:1F:45:94:6F:2F
```

校验值能检查传输是否完整，不能取代对下载来源和签名的检查。Windows 程序未使用商业代码签名证书。若系统发出安全警告，请先检查来源和文件，不要关闭系统防护。
