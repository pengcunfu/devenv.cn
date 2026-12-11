; DevEnv installer (NSIS 3, Unicode).
;
; Per-user install to %LOCALAPPDATA%\Programs\DevEnv so the built-in updater can
; replace files without elevation. User data stays in Documents\FNSoftware.
;
; Build with:
;   makensis /DAPP_VERSION=1.3.0 /DSOURCE_EXE=... /DOUTFILE=... installer.nsi

Unicode True
ManifestDPIAware true
ManifestSupportedOS Win10

!include "MUI2.nsh"
!include "x64.nsh"

!ifndef APP_VERSION
    !error "APP_VERSION is required"
!endif
!ifndef SOURCE_EXE
    !error "SOURCE_EXE is required"
!endif
!ifndef OUTFILE
    !error "OUTFILE is required"
!endif
!ifndef APP_EXE
    !define APP_EXE "燧岚开发盒子.exe"
!endif
!ifndef LICENSE_FILE
    !define LICENSE_FILE "..\LICENSE"
!endif
!ifndef NOTICE_FILE
    !define NOTICE_FILE "..\NOTICE"
!endif
!ifndef ICON_FILE
    !define ICON_FILE "..\DevEnv\Resources\icon.ico"
!endif

!define PRODUCT_NAME "燧岚开发盒子"
!define PRODUCT_PUBLISHER "燧岚"
!define PRODUCT_WEB_SITE "https://devenv.cn/"
!define PRODUCT_UNINST_KEY "Software\Microsoft\Windows\CurrentVersion\Uninstall\DevEnv"

Name "${PRODUCT_NAME} ${APP_VERSION}"
OutFile "${OUTFILE}"
InstallDir "$LOCALAPPDATA\Programs\DevEnv"
InstallDirRegKey HKCU "${PRODUCT_UNINST_KEY}" "InstallLocation"
RequestExecutionLevel user
SetCompressor /SOLID lzma
SetCompressorDictSize 64
BrandingText "${PRODUCT_PUBLISHER}"

VIProductVersion "${APP_VERSION}.0"
VIAddVersionKey /LANG=2052 "ProductName" "${PRODUCT_NAME}"
VIAddVersionKey /LANG=2052 "FileDescription" "${PRODUCT_NAME} 安装程序"
VIAddVersionKey /LANG=2052 "FileVersion" "${APP_VERSION}"
VIAddVersionKey /LANG=2052 "ProductVersion" "${APP_VERSION}"
VIAddVersionKey /LANG=2052 "CompanyName" "${PRODUCT_PUBLISHER}"
VIAddVersionKey /LANG=2052 "LegalCopyright" "Apache License 2.0"

!define MUI_ABORTWARNING
!define MUI_ICON "${ICON_FILE}"
!define MUI_UNICON "${ICON_FILE}"
!define MUI_FINISHPAGE_RUN "$INSTDIR\${APP_EXE}"
!define MUI_FINISHPAGE_RUN_TEXT "运行 ${PRODUCT_NAME}"
!define MUI_LICENSEPAGE_TEXT_TOP "请阅读以下许可协议。"

!insertmacro MUI_PAGE_WELCOME
!insertmacro MUI_PAGE_LICENSE "${LICENSE_FILE}"
!insertmacro MUI_PAGE_COMPONENTS
!insertmacro MUI_PAGE_DIRECTORY
!insertmacro MUI_PAGE_INSTFILES
!insertmacro MUI_PAGE_FINISH

!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES
!insertmacro MUI_LANGUAGE "SimpChinese"

; ---------------------------------------------------------------------------
; Init: verify 64-bit Windows, stop a running instance, check .NET runtime.
; ---------------------------------------------------------------------------
Function .onInit
    SetRegView 64
    SetShellVarContext current

    ${IfNot} ${RunningX64}
        MessageBox MB_ICONSTOP "本程序仅支持 64 位 Windows 10 / 11。" /SD IDOK
        Abort
    ${EndIf}

    ; Close the running app (gracefully first, then force) before replacing files.
    nsExec::ExecToLog 'taskkill /IM "${APP_EXE}" /T'
    Pop $0
    nsExec::ExecToLog 'taskkill /IM "Fireneb DevEnv.exe" /T'
    Pop $0
    Sleep 1200
    nsExec::ExecToLog 'taskkill /IM "${APP_EXE}" /F /T'
    Pop $0
    nsExec::ExecToLog 'taskkill /IM "Fireneb DevEnv.exe" /F /T'
    Pop $0
    Sleep 300

    ; The host is framework-dependent: warn when the .NET 10 Desktop Runtime is missing.
    ClearErrors
    FindFirst $0 $1 "$PROGRAMFILES64\dotnet\shared\Microsoft.WindowsDesktop.App\10.*"
    ${If} ${Errors}
        MessageBox MB_YESNO|MB_ICONQUESTION \
            "未检测到 .NET 10 Desktop Runtime。$\r$\n$\r$\n程序运行需要它，安装程序将继续。是否现在打开下载页面？" \
            /SD IDNO IDNO +2
        ExecShell "open" "https://dotnet.microsoft.com/download/dotnet/10.0"
    ${Else}
        FindClose $0
    ${EndIf}

    ; The Vue shell requires the WebView2 Runtime; the installer warns but continues.
    ClearErrors
    ReadRegStr $2 HKLM "SOFTWARE\WOW6432Node\Microsoft\EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}" "pv"
    ${If} $2 == ""
        ReadRegStr $2 HKLM "SOFTWARE\Microsoft\EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}" "pv"
    ${EndIf}
    ${If} $2 == ""
        ReadRegStr $2 HKCU "Software\Microsoft\EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}" "pv"
    ${EndIf}
    ${If} $2 == ""
        MessageBox MB_YESNO|MB_ICONEXCLAMATION \
            "未检测到 Microsoft Edge WebView2 Runtime。$\r$\n$\r$\n新版界面需要它，安装程序将继续。是否现在打开下载页面？" \
            /SD IDYES IDNO +2
        ExecShell "open" "https://go.microsoft.com/fwlink/p/?LinkId=2124703"
    ${EndIf}
FunctionEnd

; ---------------------------------------------------------------------------
; Install
; ---------------------------------------------------------------------------
Section "主程序" SecMain
    SectionIn RO
    SetShellVarContext current
    SetOutPath "$INSTDIR"
    SetOverwrite on

    File "/oname=${APP_EXE}" "${SOURCE_EXE}"
    File "/oname=NOTICE" "${NOTICE_FILE}"
    File "/oname=LICENSE" "${LICENSE_FILE}"

    ; 升级时移除旧文件名的程序文件，避免同目录留下两个可执行文件。
    Delete "$INSTDIR\Fireneb DevEnv.exe"
    Delete "$INSTDIR\Fireneb DevEnv.dll"

    WriteUninstaller "$INSTDIR\Uninstall.exe"

    CreateDirectory "$SMPROGRAMS\燧岚开发盒子"
    CreateShortCut "$SMPROGRAMS\燧岚开发盒子\燧岚开发盒子.lnk" "$INSTDIR\${APP_EXE}" "" "$INSTDIR\${APP_EXE}" 0
    CreateShortCut "$SMPROGRAMS\燧岚开发盒子\卸载.lnk" "$INSTDIR\Uninstall.exe"

    ; 清理旧显示名留下的快捷方式与自启项，避免升级后出现重复入口。
    Delete "$DESKTOP\Fireneb DevEnv.lnk"
    Delete "$DESKTOP\Fireneb DevEnv.CN.lnk"
    Delete "$SMPROGRAMS\Fireneb DevEnv\Fireneb DevEnv.lnk"
    Delete "$SMPROGRAMS\Fireneb DevEnv\卸载.lnk"
    RMDir "$SMPROGRAMS\Fireneb DevEnv"
    Delete "$SMPROGRAMS\Fireneb DevEnv.CN\Fireneb DevEnv.CN.lnk"
    Delete "$SMPROGRAMS\Fireneb DevEnv.CN\卸载.lnk"
    RMDir "$SMPROGRAMS\Fireneb DevEnv.CN"
    ; 旧显示名的自启项迁到新名称，避免升级后丢打开机启动。
    ReadRegStr $0 HKCU "Software\Microsoft\Windows\CurrentVersion\Run" "Fireneb DevEnv"
    ${If} $0 == ""
        ReadRegStr $0 HKCU "Software\Microsoft\Windows\CurrentVersion\Run" "Fireneb DevEnv.CN"
    ${EndIf}
    ${If} $0 != ""
        WriteRegStr HKCU "Software\Microsoft\Windows\CurrentVersion\Run" "燧岚开发盒子" '"$INSTDIR\${APP_EXE}"'
    ${EndIf}
    DeleteRegValue HKCU "Software\Microsoft\Windows\CurrentVersion\Run" "Fireneb DevEnv"
    DeleteRegValue HKCU "Software\Microsoft\Windows\CurrentVersion\Run" "Fireneb DevEnv.CN"
    DeleteRegValue HKCU "Software\Microsoft\Windows\CurrentVersion\Run" "程序盒子"
    DeleteRegValue HKCU "Software\Microsoft\Windows\CurrentVersion\Run" "ProgramBox"

    WriteRegStr HKCU "${PRODUCT_UNINST_KEY}" "DisplayName" "${PRODUCT_NAME}"
    WriteRegStr HKCU "${PRODUCT_UNINST_KEY}" "DisplayVersion" "${APP_VERSION}"
    WriteRegStr HKCU "${PRODUCT_UNINST_KEY}" "Publisher" "${PRODUCT_PUBLISHER}"
    WriteRegStr HKCU "${PRODUCT_UNINST_KEY}" "URLInfoAbout" "${PRODUCT_WEB_SITE}"
    WriteRegStr HKCU "${PRODUCT_UNINST_KEY}" "InstallLocation" "$INSTDIR"
    WriteRegStr HKCU "${PRODUCT_UNINST_KEY}" "DisplayIcon" "$INSTDIR\${APP_EXE}"
    WriteRegStr HKCU "${PRODUCT_UNINST_KEY}" "UninstallString" "$INSTDIR\Uninstall.exe"
    WriteRegStr HKCU "${PRODUCT_UNINST_KEY}" "QuietUninstallString" "$INSTDIR\Uninstall.exe /S"
    WriteRegDWORD HKCU "${PRODUCT_UNINST_KEY}" "NoModify" 1
    WriteRegDWORD HKCU "${PRODUCT_UNINST_KEY}" "NoRepair" 1
SectionEnd

Section /o "创建桌面快捷方式" SecDesktop
    SetShellVarContext current
    CreateShortCut "$DESKTOP\燧岚开发盒子.lnk" "$INSTDIR\${APP_EXE}" "" "$INSTDIR\${APP_EXE}" 0
SectionEnd

!insertmacro MUI_FUNCTION_DESCRIPTION_BEGIN
    !insertmacro MUI_DESCRIPTION_TEXT ${SecMain} "${PRODUCT_NAME} 主程序与卸载程序。"
    !insertmacro MUI_DESCRIPTION_TEXT ${SecDesktop} "在桌面上创建 ${PRODUCT_NAME} 快捷方式。"
!insertmacro MUI_FUNCTION_DESCRIPTION_END

; ---------------------------------------------------------------------------
; Uninstall
; ---------------------------------------------------------------------------
Section "Uninstall"
    SetRegView 64
    SetShellVarContext current

    nsExec::ExecToLog 'taskkill /IM "${APP_EXE}" /T'
    Pop $0
    nsExec::ExecToLog 'taskkill /IM "Fireneb DevEnv.exe" /T'
    Pop $0
    Sleep 800
    nsExec::ExecToLog 'taskkill /IM "${APP_EXE}" /F /T'
    Pop $0
    nsExec::ExecToLog 'taskkill /IM "Fireneb DevEnv.exe" /F /T'
    Pop $0
    Sleep 300

    Delete "$DESKTOP\Fireneb DevEnv.lnk"
    Delete "$DESKTOP\Fireneb DevEnv.CN.lnk"
    Delete "$DESKTOP\燧岚开发盒子.lnk"
    Delete "$SMPROGRAMS\Fireneb DevEnv\Fireneb DevEnv.lnk"
    Delete "$SMPROGRAMS\Fireneb DevEnv\卸载.lnk"
    RMDir "$SMPROGRAMS\Fireneb DevEnv"
    Delete "$SMPROGRAMS\Fireneb DevEnv.CN\Fireneb DevEnv.CN.lnk"
    Delete "$SMPROGRAMS\Fireneb DevEnv.CN\卸载.lnk"
    RMDir "$SMPROGRAMS\Fireneb DevEnv.CN"
    Delete "$SMPROGRAMS\燧岚开发盒子\燧岚开发盒子.lnk"
    Delete "$SMPROGRAMS\燧岚开发盒子\卸载.lnk"
    RMDir "$SMPROGRAMS\燧岚开发盒子"

    Delete "$INSTDIR\${APP_EXE}"
    Delete "$INSTDIR\Fireneb DevEnv.exe"
    Delete "$INSTDIR\Fireneb DevEnv.dll"
    Delete "$INSTDIR\NOTICE"
    Delete "$INSTDIR\LICENSE"
    Delete "$INSTDIR\Uninstall.exe"
    RMDir "$INSTDIR"

    DeleteRegValue HKCU "Software\Microsoft\Windows\CurrentVersion\Run" "Fireneb DevEnv"
    DeleteRegValue HKCU "Software\Microsoft\Windows\CurrentVersion\Run" "Fireneb DevEnv.CN"
    DeleteRegValue HKCU "Software\Microsoft\Windows\CurrentVersion\Run" "燧岚开发盒子"
    DeleteRegValue HKCU "Software\Microsoft\Windows\CurrentVersion\Run" "程序盒子"
    DeleteRegValue HKCU "Software\Microsoft\Windows\CurrentVersion\Run" "ProgramBox"
    DeleteRegKey HKCU "${PRODUCT_UNINST_KEY}"

    MessageBox MB_YESNO|MB_ICONQUESTION \
        "是否同时删除用户配置与数据？$\r$\n$\r$\n包括 文档\FNSoftware\DevEnv、文档\FNSoftware\SigXor 与本地缓存。$\r$\n选择「否」将保留这些数据，重新安装后可继续使用。" \
        /SD IDNO IDNO +4
    RMDir /r "$DOCUMENTS\FNSoftware\DevEnv"
    RMDir /r "$DOCUMENTS\FNSoftware\SigXor"
    RMDir /r "$LOCALAPPDATA\DevEnv"
SectionEnd
