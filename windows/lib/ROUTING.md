# 国内分流规则

两个平台使用同一份 [MetaCubeX / meta-rules-dat 数据快照](https://github.com/MetaCubeX/meta-rules-dat/tree/65cb85b26572d5d803a17fb86fae9a17c3fa2c92/geo)。原始规则文件位于 geo/geosite/cn.list 和 geo/geoip/cn.list，运行时使用同次提交的 cn.mrs 编译版，按目录重命名为 geosite.mrs 与 geoip.mrs。规则数据遵循上游许可，随附 GPL 第 3 版及来源说明。

国内直连仅使用随包的本地规则和 .cn 后缀。IP 规则带 no-resolve，仅在目标 IP 已知时匹配。规则覆盖范围有限且会变化。命中目标会使用用户本机的出口，访问方能看到本机对外 IP。全局代理模式不载入这些例外。

- geoip.list  a7cb40d7e3082bef6d33f8c3bb2039e3b210c119b456e3ab0bb18879c5d5af52
- geoip.mrs  aa4ca144d92cb78fe57d5dec51a18968e09513cbd56e525cb994808ab272eab7
- geosite.list  703c706f925afa756a404136ce2cbea856763969d241280ce55345519dc9332f
- geosite.mrs  0b8c7c4d9773471991dd65737fdb16f3bf1baf2512c8b764d4c235318f01b7c6
