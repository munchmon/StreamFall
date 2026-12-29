# StreamFall

[한국어](README.md) · [English](README.en.md) · [日本語](README.ja.md) · **简体中文**

一款将文件从电脑快速复制到 NAS 的 Windows 程序。它会同时发送多个文件，**小文件很多时**效果尤其明显。
在资源管理器中按 `Ctrl+C` 复制，然后在目标文件夹中右键选择 **用 StreamFall 粘贴** 即可。

<p>
  <img src="docs/images/zh-CN/progress-1.png" width="250" alt="复制进度窗口 30%">
  <img src="docs/images/zh-CN/progress-2.png" width="250" alt="复制进度窗口 48%">
  <img src="docs/images/zh-CN/progress-3.png" width="250" alt="复制进度窗口 65%">
</p>

水位表示进度，水流的粗细表示速度。很快就能完成的复制不会弹出窗口，全部完成后窗口会自动关闭。

## 特点

- **直接在资源管理器中使用：** 通过右键菜单、快捷键或“发送到”菜单开始，没有需要另外打开的主窗口
- **断点续传：** 大小和修改时间相同的文件会被跳过。中断后再次粘贴，只发送剩下的文件
- **不会删除文件：** 只做复制，没有删除源文件或目标文件的功能
- **失败一目了然：** 有文件未能发送时，窗口不会关闭，而是显示原因，并可只重试这些文件
- **四种语言：** 简体中文、韩语、英语、日语。首次使用时跟随 Windows 语言，可在设置中更改
- **与原文件比对（可选）：** 重新读取复制后的文件，确认与原文件一致

> 如果目标位置有同名但内容不同的文件，会**直接覆盖，不再询问**。

## 安装

从 [Releases](../../releases/latest) 下载 `StreamFall-Setup-<版本>.exe` 并运行。需要 64 位 Windows 10（1809 或更高版本）或 Windows 11。

- 在 Windows 11 上，为安装右键菜单所需的证书，会请求一次管理员权限
- 安装程序没有代码签名，Windows 可能会提示“未知发布者”
- 安装界面没有中文，会以英文显示；安装后的程序支持中文
- 之后会自动更新（可在设置中关闭）

## 使用方法

1. 在资源管理器中复制要发送的文件或文件夹（`Ctrl+C`）
2. 在目标文件夹的空白处右键，选择 **用 StreamFall 粘贴**，也可以按设置中指定的快捷键

将鼠标移到进度窗口上会出现暂停按钮。关闭窗口则停止复制。

<p>
  <img src="docs/images/zh-CN/settings.png" width="330" alt="设置：常规">
  <img src="docs/images/zh-CN/settings-nas.png" width="330" alt="设置：NAS">
</p>

## 复制引擎

| 引擎 | 方式 | NAS 端准备 |
|---|---|---|
| 自动(推荐) | 能用 NAS 加速时使用，否则使用并行复制 | |
| 并行复制 | 同时发送多个小文件；64 MB 及以上的文件分成 4 段同时发送 | 不需要 |
| NAS 加速 | 将小文件合并为一个数据流，发送到 NAS 上的接收程序 | 需要 Docker |
| robocopy | 运行 Windows 自带的复制工具 | 不需要 |

## 设置 NAS 加速（可选）

仅适用于能运行 Docker 的 NAS。不设置也可以正常复制。

1. 选定 NAS 上接收文件的文件夹，将整个 `%LocalAppData%\Programs\StreamFall\nas-agent` 文件夹复制进去
2. 将其中 `nas-agent/compose.yml` 的 `STREAMFALL_TOKEN` 改为不易猜到的密码。设置中的 **生成** 按钮可以生成安全的值
3. 在 NAS 的 Docker 应用中新建项目。存放路径选第 1 步的文件夹（即 `nas-agent` 的上一级），内容使用 `compose.yml`
4. 在设置的 **NAS** 选项卡中填写 NAS 地址（`http://<NAS地址>:8722`）、令牌，以及共享路径（第 1 步的文件夹在电脑上显示的路径），然后点击 **测试连接**

> 通信未加密。请只在家庭网络或 Tailscale 等 VPN 内使用，**不要将 8722 端口开放到互联网**。

## 隐私

文件只会从电脑发送到目标文件夹（NAS）。除此之外，只有两种情况会使用互联网：

- **检查更新：** 打开设置时，以及开启自动更新后每 6 小时一次，会访问 GitHub
- **发送意见：** 仅在您主动发送时。只会匿名发送您写的文字

设置保存在 `%AppData%\StreamFall`，复制记录保存在 `%LocalAppData%\StreamFall\logs`。NAS 令牌以未加密的形式保存在设置文件中。

## 从源代码构建

需要 [.NET 10 SDK](https://dotnet.microsoft.com/download)。项目结构、安装程序的制作和发布方法见[开发文档](docs/DEVELOPMENT.md)（韩语）。

```powershell
dotnet run --project src/StreamFall.App
dotnet test
```

## 参与贡献

这是个人项目，不接受 Pull Request。欢迎随时在 [Issues](../../issues) 中反馈问题和建议，使用中文也可以。

## 许可证

[GPL-3.0-or-later](LICENSE)。随附的开源软件许可证见 [licenses.txt](src/StreamFall.App/licenses.txt)。
