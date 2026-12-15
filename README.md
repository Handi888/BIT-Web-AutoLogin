<p align="center"><img src="assets/logo.png" width="76" alt=""></p>

<h1 align="center">BIT-Web 自动登录</h1>

<p align="center">北京理工大学校园网 · Windows 10 / 11 x64 · 学生自制，非校方应用</p>

<p align="center">
  <a href="https://github.com/Handi888/BIT-Web-AutoLogin/releases/latest/download/BIT-Web-AutoLogin.exe"><strong>下载 Windows 程序</strong></a>
  &nbsp; · &nbsp;
  <a href="https://github.com/Handi888/BIT-Web-AutoLogin/releases/latest">发行说明与 SHA-256</a>
  &nbsp; · &nbsp;
  <a href="#从源码构建">从源码构建</a>
</p>

在自己的电脑上填写一次学号和校园网密码。以后登录 Windows、唤醒电脑或重新连接 `BIT-Web` 时，程序会在后台检查网络，需要认证时再登录。已经能上网时不会重复提交，也不会注销已有连接。

## 第一次使用

1. 在 Windows 的 Wi-Fi 列表中选择 **BIT-Web**，勾选**自动连接**并连接。程序负责网页认证，Wi-Fi 的选择由 Windows 管理。
2. 从[最新发行版](https://github.com/Handi888/BIT-Web-AutoLogin/releases/latest)下载 **BIT-Web-AutoLogin.exe**。如果下载了 ZIP，请先解压。无需安装 Python、浏览器插件或配置开发环境。
3. 双击运行，填写**本人学号**和**校园网网页登录密码**，点击**保存并启用**。看到“已启用”后即可关闭设置窗口。

<p align="center"><img src="assets/settings.png" width="440" alt="首次启动时的设置窗口。填写学号和校园网密码，点击保存并启用。"></p>

> [!IMPORTANT]
> 仅在可信的校园网和个人 Windows 账户中使用。学校当前认证入口使用 **HTTP**。程序会核对网络和认证地址，但无法排除假冒热点、监听或篡改。请先阅读[数据与网络说明](SECURITY.md)。本工具不提供账号，也不能跳过学校的身份验证、计费、设备限制或验证码。

**如何确认成功？** 在开始菜单打开 **BIT-Web 自动登录**，查看顶部状态。若首次设置时已经通过浏览器登录，程序会跳过提交，保存的密码将在下次需要认证时验证。

## 管理和排查

| 需要做什么 | 操作 |
| --- | --- |
| 修改密码或换账号 | 重新填写学号和密码，点击**保存并启用**。已保存的密码不会回显。 |
| 立刻检查网络 | 点击**立即检查**。正常情况下只需等待几十秒。 |
| 提示账号异常，如 `E2553` | 已暂停自动提交。核对校园网网页登录密码，尤其注意浏览器自动填入的值。重新保存即可恢复。 |
| 一直等待 BIT-Web | 检查 Wi-Fi 网络名称、自动连接、学校分配的 IPv4 和 DNS。自定义 DNS、VPN 或网卡路由可能使网络检查不通过。 |
| 网关提示设备数已满、欠费或需要验证码 | 请使用学校的[无线网接入指南](https://itc.bit.edu.cn/fwzn/zxbl/f2c0c8e939ce4e9cace880d5403fe4b5.htm)及官方自助服务处理。 |
| 停止使用 | 点击**停用并清除账户**，删除本机登录信息及开机启动项，保留当前连接。 |
| 完全卸载 | 先停用，再关闭窗口。删除 `%LOCALAPPDATA%\BITWebAutoLogin`、开始菜单中的“BIT-Web 自动登录”快捷方式及下载的副本。 |
| 升级 | 关闭旧设置窗口，运行新版，重新输入学号和密码并保存。若存在旧的试用版启动项，请先在旧版中停用。 |

启动项只属于当前 Windows 用户，登录系统后运行。保存时程序会将自身复制到当前用户目录并创建开始菜单入口。程序不会修改 Wi-Fi 优先级，也不会自动切换到其他网络。

当前支持已知的 **BIT-Web 无线网**环境。Windows 网络配置名称须为 `BIT-Web`，IPv4 和网关位于 `10.0.0.0/8`，DNS 包含 `10.0.32.32` 或 `10.0.32.33`，且到学校网关的路径与无线网卡一致。其他校区配置、BIT-Mobile、有线网和其他学校尚未适配。

## 下载与校验

发行程序面向 Windows 10 / 11 x64，需要 .NET Framework 4.8 或更高版本。程序未进行代码签名。请从本仓库下载，并将以下命令的输出与同一版本的 `SHA256SUMS.txt` 对比。校验不一致请勿运行。

```powershell
Get-FileHash -Algorithm SHA256 .\BIT-Web-AutoLogin.exe
```

## 从源码构建

在装有 .NET Framework 4.8 的 64 位 Windows 电脑上，将源代码完整解压，在项目根目录用 PowerShell 执行

```powershell
.\Build.ps1
```

脚本使用 Windows 上的 .NET Framework C# 编译器，无需下载第三方依赖。生成的程序在 `dist\BIT-Web-AutoLogin.exe`，校验文件在同一目录。测试使用虚构账号、临时文件夹和本机回环连接，不读取真实配置、不创建实际启动项、不登录校园网。不同构建的二进制哈希可能不同。

| 位置 | 作用 |
| --- | --- |
| [Settings.cs](src/Settings.cs) · [AppControl.cs](src/AppControl.cs) | 中文设置界面、启用和停用 |
| [Startup.cs](src/Startup.cs) · [Storage.cs](src/Storage.cs) | 当前用户启动项、Windows DPAPI 加密存储 |
| [CampusNetwork.cs](src/CampusNetwork.cs) · [Agent.cs](src/Agent.cs) | 网络检查、断线与唤醒处理、失败保护 |
| [Portal.cs](src/Portal.cs) · [Srun.cs](src/Srun.cs) | 北理工认证页交互及深澜协议兼容 |
| [Tests.cs](tests/Tests.cs) | 登录流程、报文、错误分类和安装生命周期测试 |

如遇问题，请在 [Issues](https://github.com/Handi888/BIT-Web-AutoLogin/issues) 中提供程序版本、Windows 版本和脱敏后的错误码。**请勿上传学号、密码、登录请求、校园网截图或本地配置文件。**

## 许可证

[MIT License](LICENSE)。本项目由个人维护，与北京理工大学及认证系统供应商无隶属关系。
