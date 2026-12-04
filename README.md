# Antigravity ACP Bridge

A lightweight Windows desktop launcher and monitor for [`rassyy/agy-acp-bridge`](https://github.com/rassyy/agy-acp-bridge), exposing an OpenAI-compatible local endpoint (`/v1/chat/completions`) backed directly by the official Google Antigravity CLI (`agy.exe` / `agy acp`).

## Features

- **Zero Visible CMD Windows:** Runs `git.exe`, `python.exe`, and `agy.exe` silently in the background with live logs streamed directly to the application UI.
- **Bundled / Auto-Installed Portable Runtimes:** Uses bundled **Portable Git (MinGit)** and **Portable Python 3.11 Embeddable** (automatically downloaded if missing) — no global Git or Python installation required on target PCs.
- **Uses Official `agy.exe` Session:** Automatically detects the local signed-in `agy.exe` session (`default` profile) and lists available models via `agy models` with one-click Copy buttons.
- **Preflight Status & Actionable Alerts:** Displays live status badges for Portable Git, Portable Python, Antigravity CLI, and Login Session, with direct action buttons to install or sign in to `agy.exe` if missing.
- **System Tray Support:** Closing the window minimizes the bridge to the System Tray while keeping the server running. Right-click the tray icon for **Open** or **Exit**.
- **Built-in Menu Bar:**
  - **File:** Start Bridge, Stop Bridge, Open Admin Panel, Minimize to Tray, Exit.
  - **Help:** Source Code AGY ACP Bridge, About.
  - **Check for Update:** Check for remote updates and run **Update Repo AGY ACP Bridge**.
- **NSIS Dual-Language Installer:** Defaults to English (with Indonesian option), creates Start Menu (`Ismail Lowkey -> AGY AP Bridge GUI`) and Desktop shortcuts, and outputs to `publish\setupAgyAcpBridge_x86.exe`.

## Project Structure

```text
agy-acp-bridgeGUI/
├── src/
│   ├── AgyAcpBridge.csproj      # WPF project (.NET Framework 4.7.2, v0.1.1)
│   ├── app.ico                  # Application & installer icon
│   ├── app.manifest             # UAC Administrator manifest
│   ├── App.xaml / App.xaml.cs
│   ├── MainWindow.xaml / .cs
│   ├── portable/                # Bundled MinGit & Python Embeddable (auto-fetched if missing)
│   └── app/                     # Cloned rassyy/agy-acp-bridge repo (auto-cloned if missing)
├── installer.nsi                # NSIS installer script
├── run_or_publish.bat           # Build/Run/Publish menu script
├── .gitignore
└── README.md
```

## Requirements

- **Runtime (Target PC):** Windows with .NET Framework 4.7.2 and Google Antigravity CLI (`agy.exe`) installed and signed in (`irm https://antigravity.google/cli/install.ps1 | iex`).
- **Build / Publish:** .NET SDK (to build `net472`) and NSIS (`makensis.exe`, to build the installer).

## Build & Publish

Run `run_or_publish.bat`:
- **`[1] Run`**: Ensures `src\portable\` and `src\app\` exist, builds Release, and launches `AgyAcpBridge.exe`.
- **`[2] Publish`**: Builds Release and compiles the NSIS installer into `publish\setupAgyAcpBridge_x86.exe`.

## Client Configuration (Cline, Cursor, OpenAI SDK)

- **API Type:** OpenAI Compatible (Chat Completions)
- **Base URL:** `http://127.0.0.1:20130/v1`
- **API Key:** Any non-empty string (e.g. `sk-local`)
- **Model ID:** Any model shown in **Available Models** (default: `gemini-4-hydrogen-medium`)
