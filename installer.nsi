; NSIS Installer Script for Antigravity ACP Bridge
; Default Language: English (with Indonesian language option)

!include "MUI2.nsh"

!define PRODUCT_NAME "Antigravity ACP Bridge"
!ifndef PRODUCT_VERSION
  !define PRODUCT_VERSION "0.3.5"
!endif
!define PRODUCT_PUBLISHER "AgyAcpBridge"
!define PRODUCT_EXE "AgyAcpBridge.exe"
!define PRODUCT_UNINST_KEY "Software\Microsoft\Windows\CurrentVersion\Uninstall\AgyAcpBridge"
!define SOURCE_DIR "src\bin\Release\net472"

Name "${PRODUCT_NAME} ${PRODUCT_VERSION}"
OutFile "publish\setupAgyAcpBridge_v${PRODUCT_VERSION}_x86.exe"
InstallDir "$PROGRAMFILES\Antigravity ACP Bridge"
InstallDirRegKey HKLM "Software\AgyAcpBridge" "Install_Dir"
RequestExecutionLevel admin
SetCompressor /SOLID lzma

; Show language selection dialog with English as default
!define MUI_ICON "src\app.ico"
!define MUI_UNICON "src\app.ico"
!define MUI_LANGDLL_ALLLANGUAGES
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
LangString MSG_RUNNING_APP ${LANG_ENGLISH} "${PRODUCT_NAME} is currently running. Please close it before continuing installation."
LangString MSG_RUNNING_APP ${LANG_INDONESIAN} "${PRODUCT_NAME} sedang berjalan. Harap tutup aplikasi terlebih dahulu sebelum melanjutkan instalasi."

LangString MSG_RUNNING_UNINST ${LANG_ENGLISH} "${PRODUCT_NAME} is currently running. Please close it before uninstalling."
LangString MSG_RUNNING_UNINST ${LANG_INDONESIAN} "${PRODUCT_NAME} sedang berjalan. Harap tutup aplikasi terlebih dahulu sebelum menghapus instalasi."

LangString DESC_SHORTCUT_UNINST ${LANG_ENGLISH} "Uninstall AGY AP Bridge GUI"
LangString DESC_SHORTCUT_UNINST ${LANG_INDONESIAN} "Hapus Instalasi AGY AP Bridge GUI"

Function .onInit
    ; Language Selection Dialog (English default)
    !insertmacro MUI_LANGDLL_DISPLAY
FunctionEnd

Function un.onInit
    !insertmacro MUI_UNGETLANGUAGE
FunctionEnd

Section "MainSection" SEC01
    SetOutPath "$INSTDIR"

    ; Copy all build output files including bundled portable git & python
    File /r "${SOURCE_DIR}\*.*"

    ; Store installation path and uninstaller
    WriteRegStr HKLM "Software\AgyAcpBridge" "Install_Dir" "$INSTDIR"
    WriteRegStr HKLM "${PRODUCT_UNINST_KEY}" "DisplayName" "${PRODUCT_NAME}"
    WriteRegStr HKLM "${PRODUCT_UNINST_KEY}" "DisplayVersion" "${PRODUCT_VERSION}"
    WriteRegStr HKLM "${PRODUCT_UNINST_KEY}" "Publisher" "${PRODUCT_PUBLISHER}"
    WriteRegStr HKLM "${PRODUCT_UNINST_KEY}" "UninstallString" '"$INSTDIR\uninstall.exe"'
    WriteRegStr HKLM "${PRODUCT_UNINST_KEY}" "DisplayIcon" "$INSTDIR\${PRODUCT_EXE}"
    WriteRegDWORD HKLM "${PRODUCT_UNINST_KEY}" "NoModify" 1
    WriteRegDWORD HKLM "${PRODUCT_UNINST_KEY}" "NoRepair" 1

    WriteUninstaller "$INSTDIR\uninstall.exe"

    ; Start Menu & Desktop Shortcuts
    CreateDirectory "$SMPROGRAMS\Ismail Lowkey\AGY AP Bridge GUI"
    CreateShortCut "$SMPROGRAMS\Ismail Lowkey\AGY AP Bridge GUI\AGY AP Bridge GUI.lnk" "$INSTDIR\${PRODUCT_EXE}"
    CreateShortCut "$SMPROGRAMS\Ismail Lowkey\AGY AP Bridge GUI\$(DESC_SHORTCUT_UNINST).lnk" "$INSTDIR\uninstall.exe"
    CreateShortCut "$DESKTOP\AGY AP Bridge GUI.lnk" "$INSTDIR\${PRODUCT_EXE}"
SectionEnd

Section "Uninstall"
    Delete "$DESKTOP\AGY AP Bridge GUI.lnk"
    Delete "$SMPROGRAMS\Ismail Lowkey\AGY AP Bridge GUI\AGY AP Bridge GUI.lnk"
    Delete "$SMPROGRAMS\Ismail Lowkey\AGY AP Bridge GUI\$(DESC_SHORTCUT_UNINST).lnk"
    RMDir "$SMPROGRAMS\Ismail Lowkey\AGY AP Bridge GUI"
    RMDir "$SMPROGRAMS\Ismail Lowkey"

    RMDir /r "$INSTDIR"

    DeleteRegKey HKLM "${PRODUCT_UNINST_KEY}"
    DeleteRegKey HKLM "Software\AgyAcpBridge"
SectionEnd
