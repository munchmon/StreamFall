# StreamFall

[한국어](README.md) · **English** · [日本語](README.ja.md) · [简体中文](README.zh-CN.md)

**Copy many files at once, fast.**

Ever sat waiting while a folder with thousands of files crawls along? StreamFall is a free Windows app that cuts the wait by copying many files at the same time.
There is nothing new to learn. Press `Ctrl+C` as usual, then **right-click → Paste with StreamFall** in the destination folder.

**[⬇ Download for free](../../releases/latest)** · Windows 10/11 · No ads, no sign-up

<img src="docs/images/en/paste.png" width="850" alt="Copy files with Ctrl+C in Explorer, choose Paste with StreamFall from the right-click menu, and copying starts right away">

<sub>Illustration. The items in the actual menu differ from PC to PC.</sub>

## 5,000 files: 8.7 s → 2.2 s

<img src="docs/images/en/speed.png" width="640" alt="Copy time: 5,000 files, StreamFall 2.2 s, Explorer 8.7 s. 300 photo-sized files, 1.7 s and 1.2 s. One 3 GB file, 5.2 s and 4.7 s">

Folders full of little files, such as documents, source code and websites, copied **about 3 to 4 times faster** than with Explorer.
When each file is large, such as photos and videos, Explorer was slightly faster (by about 0.5 s for 1 GB).

<details>
<summary>How this was measured</summary>

- Copying within one NVMe SSD on Windows 11, Ryzen 5 PRO 6650H, with Windows Security real-time scanning on
- The Explorer figures come from calling the Windows shell copy function (with its progress window) from a script. Source files were read once beforehand, so they were cached in memory
- Median of 5 alternating runs, each started after pending disk writes had finished. StreamFall's times include starting and closing the program (about 0.4 s)
- The 5,000 files were measured in two sessions, giving 2.9 and 4.0 times. The chart shows the second
- Results for the 3 GB file varied widely (Explorer 4.2–10.4 s, StreamFall 4.5–11.8 s)
- Measured with a development build of 0.3.1 and default settings. Results depend on the disk and the files; network folders and USB drives have not been measured yet
- On another PC with a development build, Explorer was also faster when copying one 2 GB file to a different drive: StreamFall 1.0 s and Explorer 0.6 s to an SSD, 9.8 s and 8.7 s to a hard disk

</details>

## Why you'll like it

- **Works the way you already do:** start from the right-click menu, a hotkey, or the "Send to" menu. No app to open first
- **Picks up where it left off:** if a copy is interrupted, paste again and only the remaining files are copied
- **Your originals are safe:** it only copies. It has no feature that deletes source or destination files
- **Clear about problems:** if a file could not be copied, it tells you why and lets you retry just those files
- **Can verify the result (optional):** re-reads the copied files and compares them with the originals
- **Four languages:** English, Korean, Japanese and Simplified Chinese

> If the destination has a file with the same name but different content, it is **overwritten without asking**. Check first if the folder holds anything important.

## Progress window

The water level is the progress; the width of the stream is the speed. Quick copies show no window at all, and the window closes itself when the copy is done.

<p>
  <img src="docs/images/en/progress-1.png" width="250" alt="Copy progress 35%">
  <img src="docs/images/en/progress-2.png" width="250" alt="Copy progress 55%">
  <img src="docs/images/en/progress-3.png" width="250" alt="Copy progress 70%">
</p>

Hover over the window for a pause button. Closing it stops the copy.

## Install

Download `StreamFall-Setup-<version>.exe` from [Releases](../../releases/latest) and run it. Requires 64-bit Windows 10 (1809 or later) or 11.

- On Windows 11, you are asked for administrator permission once, to install the certificate for the context menu
- The installer is not code-signed, so Windows may warn about an unknown publisher
- Updates are automatic afterwards (you can turn this off in the settings)

## Usage

1. Copy files or folders in Explorer (`Ctrl+C`)
2. Right-click an empty area of the destination folder and choose **Paste with StreamFall**, or press the hotkey you set in the settings

Start StreamFall from the Start menu to open the settings.

<img src="docs/images/en/settings.png" width="330" alt="Settings: General">

## Copying to a NAS (optional)

Copying to network folders just works. If your NAS can run Docker, you can also use **NAS boost**, which packs small files into one stream.

1. Choose the NAS folder that will receive files, and copy the whole `%LocalAppData%\Programs\StreamFall\nas-agent` folder into it
2. In the copied `nas-agent/compose.yml`, change `STREAMFALL_TOKEN` to a password that is hard to guess. The **Create** button in the settings generates a safe one
3. Create a project in the NAS's Docker app. Set its path to the folder from step 1 (the one that contains `nas-agent`) and use the contents of `compose.yml`
4. In the **NAS** tab of the settings, enter the NAS address (`http://<nas-address>:8722`), the token, and, as the shared folder, the path of the step 1 folder as seen from your PC. Then press **Test connection**

> Traffic is not encrypted. Use it only on your home network or inside a VPN such as Tailscale, and **never expose port 8722 to the internet**.

<img src="docs/images/en/settings-nas.png" width="330" alt="Settings: NAS">

## Privacy

Your files are copied only to the folder you choose. The app uses the internet in just two cases:

- **Update checks:** it contacts GitHub when you open the settings and, if automatic updates are on, once every 6 hours
- **Feedback:** only when you send it. Just the text you wrote is sent, anonymously

Settings are stored in `%AppData%\StreamFall` and copy logs in `%LocalAppData%\StreamFall\logs`. The NAS token is stored unencrypted in the settings file.

## Build from source

You need the [.NET 10 SDK](https://dotnet.microsoft.com/download). The [development notes](docs/DEVELOPMENT.md) (in Korean) cover the structure, installer and releases.

```powershell
dotnet run --project src/StreamFall.App
dotnet test
```

## Contributing

This is a one-person project, so pull requests are not accepted. Bug reports and ideas are always welcome in [Issues](../../issues), in any language.

## License

[GPL-3.0-or-later](LICENSE). Licenses of bundled open-source software are in [licenses.txt](src/StreamFall.App/licenses.txt).
