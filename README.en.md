# StreamFall

[한국어](README.md) · **English** · [日本語](README.ja.md) · [简体中文](README.zh-CN.md)

A Windows app that copies files from your PC to a NAS, fast. It shines with **lots of small files**, sending many at once.
Copy files in Explorer with `Ctrl+C`, then right-click inside the destination folder and choose **StreamFall로 붙여넣기** ("Paste with StreamFall").

> The app's interface is currently **Korean only**. Korean labels are shown below next to their meaning.

<p>
  <img src="docs/images/progress-1.png" width="250" alt="Copy progress 26%">
  <img src="docs/images/progress-2.png" width="250" alt="Copy progress 45%">
  <img src="docs/images/progress-3.png" width="250" alt="Copy progress 61%">
</p>

The water level is the progress; the width of the stream is the speed. Quick copies show no window at all, and the window closes itself when the copy is done.

## Features

- **Right from Explorer:** start from the context menu, a hotkey, or the "Send to" menu. There is no main window to manage
- **Resumable:** files with the same size and modified time are skipped, so pasting again after an interruption sends only what is left
- **Never deletes:** it only copies. Nothing in the source or destination is ever removed
- **Clear failures:** if a file could not be sent, the window stays open, tells you why, and lets you retry just those files
- **Optional verification:** re-reads the copied files and compares them with the originals

> If the destination has a file with the same name but different content, it is **overwritten without asking**.

## Install

Download `StreamFall-Setup-<version>.exe` from [Releases](../../releases/latest) and run it. Requires 64-bit Windows 10 (1809 or later) or 11.

- On Windows 11, you are asked for administrator permission once, to install the certificate for the context menu
- The installer is not code-signed, so Windows may warn about an unknown publisher
- Updates are automatic afterwards (you can turn this off in the settings)

## Usage

1. Copy files or folders in Explorer (`Ctrl+C`)
2. Right-click an empty area of the destination folder and choose **StreamFall로 붙여넣기**, or press the hotkey you set in the settings

Hover over the progress window for a pause button. Closing the window stops the copy.

<p>
  <img src="docs/images/settings.png" width="330" alt="Settings: General">
  <img src="docs/images/settings-nas.png" width="330" alt="Settings: NAS">
</p>

## Copy engines

| Engine | How it works | Setup on the NAS |
|---|---|---|
| Automatic, recommended (자동) | Uses NAS acceleration when available, otherwise parallel copy | |
| Parallel copy (자체 병렬 복사) | Sends many small files at once; splits files of 64 MB or more into 4 parts | None |
| NAS acceleration (NAS 가속) | Packs small files into one stream for a receiver on the NAS | Docker |
| robocopy | Runs the copy tool built into Windows | None |

## NAS acceleration (optional)

Only for a NAS that can run Docker. Copying works without it.

1. Choose the NAS folder that will receive files, and copy the whole `%LocalAppData%\Programs\StreamFall\nas-agent` folder into it
2. In the copied `nas-agent/compose.yml`, change `STREAMFALL_TOKEN` to a password that is hard to guess. The **만들기** (Create) button in the settings generates a safe one
3. Create a project in the NAS's Docker app. Set its path to the folder from step 1 (the one that contains `nas-agent`) and use the contents of `compose.yml`
4. In the **NAS** tab of the settings, enter the NAS address (NAS 주소, `http://<nas-address>:8722`), the token (토큰), and the path of the step 1 folder as seen from your PC (공유 경로). Then press **연결 확인** (Test connection)

> Traffic is not encrypted. Use it only on your home network or inside a VPN such as Tailscale, and **never expose port 8722 to the internet**.

## Privacy

Your files go only from your PC to the destination folder (the NAS). Besides that, the app uses the internet in just two cases:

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
