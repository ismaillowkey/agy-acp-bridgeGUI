; NSIS Installer Script for Antigravity ACP Bridge
; Default Language: English (with Indonesian language option)

!include "MUI2.nsh"
!include "LogicLib.nsh"

!define PRODUCT_NAME "Antigravity ACP Bridge"
!ifndef PRODUCT_VERSION
  !define PRODUCT_VERSION "0.3.10"
!endif
!define PRODUCT_PUBLISHER "Ismail Lowkey"
!define PRODUCT_EXE "AgyAcpBridge.exe"
!define PRODUCT_UNINST_KEY "Software\Microsoft\Windows\CurrentVersion\Uninstall\AgyAcpBridge"
!define SOURCE_DIR "src\bin\Release\net472"

Name "${PRODUCT_NAME} ${PRODUCT_VERSION}"
OutFile "publish\setupAgyAcpBridge_v${PRODUCT_VERSION}_x86.exe"
InstallDir "$LOCALAPPDATA\Programs\Antigravity ACP Bridge"
InstallDirRegKey HKCU "Software\AgyAcpBridge" "Install_Dir"
RequestExecutionLevel admin
SetCompressor /SOLID lzma

; Show language selection dialog with English as default and remember choice for uninstaller
!define MUI_ICON "src\app.ico"
!define MUI_UNICON "src\app.ico"
!define MUI_LANGDLL_ALLLANGUAGES
!define MUI_LANGDLL_ALWAYSSHOW
!define MUI_LANGDLL_REGISTRY_ROOT "HKCU"
!define MUI_LANGDLL_REGISTRY_KEY "Software\AgyAcpBridge"
!define MUI_LANGDLL_REGISTRY_VALUENAME "Installer Language"
!define MUI_ABORTWARNING

; Welcome and Finish pages
!define MUI_FINISHPAGE_RUN "$INSTDIR\${PRODUCT_EXE}"

!insertmacro MUI_PAGE_WELCOME
!insertmacro MUI_PAGE_DIRECTORY
!insertmacro MUI_PAGE_INSTFILES
!insertmacro MUI_PAGE_FINISH

!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES
!insertmacro MUI_UNPAGE_FINISH

; Languages (English MUST be first so it is the default)
!insertmacro MUI_LANGUAGE "English"
!insertmacro MUI_LANGUAGE "Indonesian"

; Localized Strings
LangString MSG_RUNNING_APP ${LANG_ENGLISH} "${PRODUCT_NAME} is currently running.$\r$\nClick Yes to close it automatically and continue installation, or No to cancel."
LangString MSG_RUNNING_APP ${LANG_INDONESIAN} "${PRODUCT_NAME} sedang berjalan.$\r$\nKlik Yes untuk menutupnya secara otomatis dan melanjutkan instalasi, atau No untuk membatalkan."

LangString MSG_RUNNING_UNINST ${LANG_ENGLISH} "${PRODUCT_NAME} is currently running.$\r$\nClick Yes to close it automatically and continue uninstalling, or No to cancel."
LangString MSG_RUNNING_UNINST ${LANG_INDONESIAN} "${PRODUCT_NAME} sedang berjalan.$\r$\nKlik Yes untuk menutupnya secara otomatis dan melanjutkan penghapusan instalasi, atau No untuk membatalkan."

LangString DESC_SHORTCUT_UNINST ${LANG_ENGLISH} "Uninstall AGY AP Bridge GUI"
LangString DESC_SHORTCUT_UNINST ${LANG_INDONESIAN} "Hapus Instalasi AGY AP Bridge GUI"

Function .onInit
    ; Language Selection Dialog (English default)
    !insertmacro MUI_LANGDLL_DISPLAY

    ; Detect if application is currently running and ask to close before installing/upgrading
    nsExec::Exec '"$SYSDIR\cmd.exe" /C tasklist /FI "IMAGENAME eq ${PRODUCT_EXE}" /NH | find /I "${PRODUCT_EXE}" >nul'
    Pop $0
    ${If} $0 == 0
        MessageBox MB_YESNO|MB_ICONQUESTION "$(MSG_RUNNING_APP)" IDYES close_app_inst
        Abort
        close_app_inst:
        nsExec::Exec '"$SYSDIR\taskkill.exe" /F /T /IM "${PRODUCT_EXE}"'
        Pop $0
        Sleep 500
    ${EndIf}
FunctionEnd

Function un.onInit
    !insertmacro MUI_UNGETLANGUAGE

    ; Detect if application is currently running and ask to close before uninstalling
    nsExec::Exec '"$SYSDIR\cmd.exe" /C tasklist /FI "IMAGENAME eq ${PRODUCT_EXE}" /NH | find /I "${PRODUCT_EXE}" >nul'
    Pop $0
    ${If} $0 == 0
        MessageBox MB_YESNO|MB_ICONQUESTION "$(MSG_RUNNING_UNINST)" IDYES close_app_uninst
        Abort
        close_app_uninst:
        nsExec::Exec '"$SYSDIR\taskkill.exe" /F /T /IM "${PRODUCT_EXE}"'
        Pop $0
        Sleep 500
    ${EndIf}
FunctionEnd

Section "MainSection" SEC01
    ; Terminate any running app or bundled Python processes before upgrading/cleaning old install
    nsExec::Exec '"$SYSDIR\taskkill.exe" /F /T /IM "${PRODUCT_EXE}"'
    Pop $0
    ReadRegStr $R0 HKLM "Software\AgyAcpBridge" "Install_Dir"
    nsExec::Exec `powershell.exe -NoProfile -WindowStyle Hidden -Command "$$targets = @('$INSTDIR', '$R0', '$PROGRAMFILES\Antigravity ACP Bridge', '$PROGRAMFILES64\Antigravity ACP Bridge') | Where-Object { $$_ }; Get-CimInstance Win32_Process | Where-Object { $$_.Name -eq 'python.exe' -and $$_.ExecutablePath } | ForEach-Object { $$ep = $$_.ExecutablePath; if ($$targets | Where-Object { $$ep.StartsWith($$_, [System.StringComparison]::OrdinalIgnoreCase) }) { Stop-Process -Id $$_.ProcessId -Force -ErrorAction SilentlyContinue } }"`
    Pop $0
    Sleep 400

    ; Remove legacy Program Files installation folder and HKLM uninstall entries on upgrade
    ${If} $R0 != ""
    ${AndIf} $R0 != $INSTDIR
        ${If} ${FileExists} "$R0\*.*"
            RMDir /r "$R0"
        ${EndIf}
    ${EndIf}
    ${If} "$PROGRAMFILES\Antigravity ACP Bridge" != $INSTDIR
        ${If} ${FileExists} "$PROGRAMFILES\Antigravity ACP Bridge\*.*"
            RMDir /r "$PROGRAMFILES\Antigravity ACP Bridge"
        ${EndIf}
    ${EndIf}
    ${If} "$PROGRAMFILES64\Antigravity ACP Bridge" != $INSTDIR
        ${If} ${FileExists} "$PROGRAMFILES64\Antigravity ACP Bridge\*.*"
            RMDir /r "$PROGRAMFILES64\Antigravity ACP Bridge"
        ${EndIf}
    ${EndIf}
    DeleteRegKey HKLM "${PRODUCT_UNINST_KEY}"
    DeleteRegKey HKLM "Software\AgyAcpBridge"

    SetOutPath "$INSTDIR"

    ; Copy all build output files including bundled portable git & python
    File /r "${SOURCE_DIR}\*.*"

    ; Store per-user installation path and uninstaller
    WriteRegStr HKCU "Software\AgyAcpBridge" "Install_Dir" "$INSTDIR"
    WriteRegStr HKCU "${PRODUCT_UNINST_KEY}" "DisplayName" "${PRODUCT_NAME}"
    WriteRegStr HKCU "${PRODUCT_UNINST_KEY}" "DisplayVersion" "${PRODUCT_VERSION}"
    WriteRegStr HKCU "${PRODUCT_UNINST_KEY}" "Publisher" "${PRODUCT_PUBLISHER}"
    WriteRegStr HKCU "${PRODUCT_UNINST_KEY}" "UninstallString" '"$INSTDIR\uninstall.exe"'
    WriteRegStr HKCU "${PRODUCT_UNINST_KEY}" "DisplayIcon" "$INSTDIR\${PRODUCT_EXE}"
    WriteRegDWORD HKCU "${PRODUCT_UNINST_KEY}" "NoModify" 1
    WriteRegDWORD HKCU "${PRODUCT_UNINST_KEY}" "NoRepair" 1

    WriteUninstaller "$INSTDIR\uninstall.exe"

    ; Start Menu & Desktop Shortcuts
    CreateDirectory "$SMPROGRAMS\Ismail Lowkey\AGY AP Bridge GUI"
    CreateShortCut "$SMPROGRAMS\Ismail Lowkey\AGY AP Bridge GUI\AGY AP Bridge GUI.lnk" "$INSTDIR\${PRODUCT_EXE}"
    CreateShortCut "$SMPROGRAMS\Ismail Lowkey\AGY AP Bridge GUI\$(DESC_SHORTCUT_UNINST).lnk" "$INSTDIR\uninstall.exe"
    CreateShortCut "$DESKTOP\AGY AP Bridge GUI.lnk" "$INSTDIR\${PRODUCT_EXE}"
SectionEnd

Section "Uninstall"
    ; Terminate any running app or bundled Python processes inside install dir before deleting files
    nsExec::Exec '"$SYSDIR\taskkill.exe" /F /T /IM "${PRODUCT_EXE}"'
    Pop $0
    nsExec::Exec `powershell.exe -NoProfile -WindowStyle Hidden -Command "$$inst = '$INSTDIR'; Get-CimInstance Win32_Process | Where-Object { $$_.Name -eq 'python.exe' -and $$_.ExecutablePath -and $$_.ExecutablePath.StartsWith($$inst, [System.StringComparison]::OrdinalIgnoreCase) } | ForEach-Object { Stop-Process -Id $$_.ProcessId -Force -ErrorAction SilentlyContinue }"`
    Pop $0
    Sleep 500

    Delete "$DESKTOP\AGY AP Bridge GUI.lnk"
    Delete "$SMPROGRAMS\Ismail Lowkey\AGY AP Bridge GUI\AGY AP Bridge GUI.lnk"
    Delete "$SMPROGRAMS\Ismail Lowkey\AGY AP Bridge GUI\$(DESC_SHORTCUT_UNINST).lnk"
    RMDir "$SMPROGRAMS\Ismail Lowkey\AGY AP Bridge GUI"
    RMDir "$SMPROGRAMS\Ismail Lowkey"

    RMDir /r "$INSTDIR"

    DeleteRegKey HKCU "${PRODUCT_UNINST_KEY}"
    DeleteRegKey HKCU "Software\AgyAcpBridge"
    DeleteRegKey HKLM "${PRODUCT_UNINST_KEY}"
    DeleteRegKey HKLM "Software\AgyAcpBridge"
SectionEnd
