# StreamFall

[한국어](README.md) · [English](README.en.md) · [日本語](README.ja.md) · **简体中文**

**大量文件，一次快速复制。**

复制一个装有几千个文件的文件夹时，是不是总要等很久？StreamFall 是一款免费的 Windows 程序，通过同时复制多个文件来缩短等待时间。
不需要学习新操作。像平时一样按 `Ctrl+C` 复制，然后在目标文件夹中 **右键 → 用 StreamFall 粘贴** 即可。

**[⬇ 免费下载](../../releases/latest)** · Windows 10/11 · 无广告，无需注册

<img src="docs/images/zh-CN/paste.png" width="850" alt="在资源管理器中按 Ctrl+C 复制，从右键菜单选择用 StreamFall 粘贴，立即开始复制的示意图">

<sub>此图为示意图，实际菜单中的项目因电脑而异。</sub>

## 5,000 个文件：8.7 秒 → 2.2 秒

<img src="docs/images/zh-CN/speed.png" width="640" alt="复制用时对比：5,000 个文件，StreamFall 2.2 秒，资源管理器 8.7 秒；300 个照片大小的文件为 1.7 秒和 1.2 秒；1 个 3 GB 文件为 5.2 秒和 4.7 秒">

对于文档、源代码、网站等零碎文件很多的文件夹，复制速度约为资源管理器的 **3~4 倍**。
如果每个文件都比较大（如照片、视频），资源管理器会稍快一些（1 GB 约相差 0.5 秒）。

<details>
<summary>测量方法</summary>

- 在同一块 NVMe SSD 内复制。Windows 11，Ryzen 5 PRO 6650H，Windows 安全中心的实时保护处于开启状态
- 资源管理器一侧是用脚本调用 Windows Shell 的复制功能（含进度窗口）测得的。源文件事先读取过一次，已缓存在内存中
- 每次都等磁盘写入完成后再开始，交替各测 5 次，取中位数。StreamFall 的用时包含程序启动和退出的时间（约 0.4 秒）
- 5,000 个文件测了两轮，分别为 2.9 倍和 4.0 倍，图表为第二轮的结果
- 3 GB 文件的结果波动较大（资源管理器 4.2~10.4 秒，StreamFall 4.5~11.8 秒）
- 使用 0.3.1 开发版和默认设置测量。结果会因磁盘和文件类型而异，网络和 USB 磁盘尚未测量
- 在另一台电脑上用开发版将 1 个 2 GB 文件复制到其他驱动器时，同样是资源管理器更快：复制到固态硬盘为 StreamFall 1.0 秒、资源管理器 0.6 秒，复制到机械硬盘为 9.8 秒和 8.7 秒

</details>

## 好用在哪里

- **沿用平时的操作：** 通过右键菜单、快捷键或“发送到”菜单直接开始，无需先打开程序
- **中断后接着复制：** 再次粘贴，只复制剩下的文件
- **原文件很安全：** 只做复制，没有删除源文件或目标文件的功能
- **问题清楚可见：** 有文件未能复制时会显示原因，并可只重试这些文件
- **可确认复制结果（可选）：** 重新读取复制后的文件，与原文件比对
- **四种语言：** 简体中文、韩语、英语、日语

> 如果目标位置有同名但内容不同的文件，会**直接覆盖，不再询问**。文件夹中有重要文件时，请先确认。

## 进度窗口

水位表示进度，水流的粗细表示速度。很快就能完成的复制不会弹出窗口，全部完成后窗口会自动关闭。

<p>
  <img src="docs/images/zh-CN/progress-1.png" width="250" alt="复制进度窗口 30%">
  <img src="docs/images/zh-CN/progress-2.png" width="250" alt="复制进度窗口 48%">
  <img src="docs/images/zh-CN/progress-3.png" width="250" alt="复制进度窗口 65%">
</p>

将鼠标移到窗口上会出现暂停按钮。关闭窗口则停止复制。

## 安装

从 [Releases](../../releases/latest) 下载 `StreamFall-Setup-<版本>.exe` 并运行。需要 64 位 Windows 10（1809 或更高版本）或 Windows 11。

- 在 Windows 11 上，为安装右键菜单所需的证书，会请求一次管理员权限
- 安装程序没有代码签名，Windows 可能会提示“未知发布者”
- 安装界面没有中文，会以英文显示；安装后的程序支持中文
- 之后会自动更新（可在设置中关闭）

## 使用方法

1. 在资源管理器中复制文件或文件夹（`Ctrl+C`）
2. 在目标文件夹的空白处右键，选择 **用 StreamFall 粘贴**，也可以按设置中指定的快捷键

从开始菜单启动 StreamFall 会打开设置窗口。

<img src="docs/images/zh-CN/settings.png" width="330" alt="设置：常规">

## 复制到 NAS（可选）

也可以直接复制到网络文件夹。如果 NAS 能运行 Docker，还可以使用 **NAS 加速**，将小文件合并为一个数据流发送。

1. 选定 NAS 上接收文件的文件夹，将整个 `%LocalAppData%\Programs\StreamFall\nas-agent` 文件夹复制进去
2. 将其中 `nas-agent/compose.yml` 的 `STREAMFALL_TOKEN` 改为不易猜到的密码。设置中的 **生成** 按钮可以生成安全的值
3. 在 NAS 的 Docker 应用中新建项目。存放路径选第 1 步的文件夹（即 `nas-agent` 的上一级），内容使用 `compose.yml`
4. 在设置的 **NAS** 选项卡中填写 NAS 地址（`http://<NAS地址>:8722`）、令牌，以及共享路径（第 1 步的文件夹在电脑上显示的路径），然后点击 **测试连接**

> 通信未加密。请只在家庭网络或 Tailscale 等 VPN 内使用，**不要将 8722 端口开放到互联网**。

<img src="docs/images/zh-CN/settings-nas.png" width="330" alt="设置：NAS">

## 隐私

文件只会复制到您选择的文件夹。只有两种情况会使用互联网：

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
