# AGY AP Bridge GUI ⚡

> OpenAI-compatible local gateway for Google Antigravity CLI (`agy acp`)  
> *Developed by Ismail Lowkey*

![Platform](https://img.shields.io/badge/Platform-Windows%20x86%20%7C%20x64-blue)
![Framework](https://img.shields.io/badge/.NET%20Framework-4.7.2-blueviolet)
![Protocol](https://img.shields.io/badge/Protocol-OpenAI%20%7C%20ACP-red)
![Backend](https://img.shields.io/badge/Backend-Antigravity%20CLI-brightgreen)
![License](https://img.shields.io/badge/License-MIT-black)

---

## 📥 Download Latest Installer

Download the latest setup installer from the [GitHub Releases](https://github.com/ismaillowkey/agy-acp-bridgeGUI/releases) page:

| File | Platform | Download Link |
| :--- | :--- | :--- |
| **AGY AP Bridge GUI (Setup Installer)** | Windows 10 / 11 (64-bit) | [Download Setup (.exe)](https://github.com/ismaillowkey/agy-acp-bridgeGUI/releases/latest) |

---

## Overview

A lightweight Windows desktop launcher and monitor for [`rassyy/agy-acp-bridge`](https://github.com/rassyy/agy-acp-bridge), exposing an OpenAI-compatible local endpoint (`/v1/chat/completions`) backed directly by the official Google Antigravity CLI (`agy.exe` / `agy acp`).

![AGY AP Bridge GUI](docs/screenshot.png)

## Features

- **Zero Visible CMD Windows:** Runs `git.exe`, `python.exe`, and `agy.exe` silently in the background with live logs streamed directly to the application UI.
- **Bundled / Auto-Installed Portable Runtimes:** Uses bundled **Portable Git (MinGit)** and **Portable Python Embeddable** (automatically downloaded if missing) — no global Git or Python installation required on target PCs.
- **Uses Official `agy.exe` Session:** Automatically detects the local signed-in `agy.exe` session (`default` profile) and lists available models via `agy models` with one-click Copy buttons.
- **Preflight Status & Actionable Alerts:** Displays live status badges for Portable Git, Portable Python, Antigravity CLI, and Login Session, with direct action buttons to install or sign in to `agy.exe` if missing.
- **System Tray Support:** Closing the window minimizes the bridge to the System Tray while keeping the server running. Right-click the tray icon for **Open** or **Exit**.
- **Built-in Menu Bar:**
  - **File:** Minimize to Tray, Exit.
  - **Help:** Source Code AGY ACP Bridge, Source Code Agy ACP Bridge GUI, About.
  - **Check for Update:** Check for App GUI updates (`Check for Update App GUI`) and update the core repo (`Update Repo AGY ACP Bridge`).


## Project Structure

```text
agy-acp-bridgeGUI/
├── src/
│   ├── AgyAcpBridge.csproj      # Project (.NET Framework 4.7.2)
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
- **`[2] Publish`**: Builds Release and compiles the NSIS installer into `publish\setupAgyAcpBridge_v<version>_x86.exe`.

## Client Configuration (Cline, Cursor, OpenAI SDK)

- **API Type:** OpenAI Compatible (Chat Completions)
- **Base URL:** `http://127.0.0.1:20130/v1`
- **API Key:** Any non-empty string (e.g. `sk-local`)
- **Model ID:** Any model shown in **Available Models** (default: `gemini-4-hydrogen-medium`)
