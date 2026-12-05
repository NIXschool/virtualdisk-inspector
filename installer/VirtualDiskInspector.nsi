; NSIS installer for VirtualDisk Inspector (built on Linux/WSL with makensis, see build.sh)
Unicode true
!include "MUI2.nsh"
!include "x64.nsh"

!ifndef VERSION
  !define VERSION "0.0.0"
!endif
!ifndef DIST
  !define DIST "..\dist"
!endif

!define APPNAME "VirtualDisk Inspector"
!define EXENAME "VirtualDiskInspector.exe"
!define PROGID "VirtualDiskInspector.Image"
!define UNINSTKEY "Software\Microsoft\Windows\CurrentVersion\Uninstall\VirtualDiskInspector"

Name "${APPNAME} ${VERSION}"
OutFile "${DIST}\VirtualDiskInspector-${VERSION}-setup.exe"
InstallDir "$PROGRAMFILES64\${APPNAME}"
InstallDirRegKey HKLM "Software\VirtualDiskInspector" "InstallDir"
RequestExecutionLevel admin
SetCompressor /SOLID lzma
VIProductVersion "${VERSION}.0"
VIAddVersionKey "ProductName" "${APPNAME}"
VIAddVersionKey "FileDescription" "${APPNAME} Setup"
VIAddVersionKey "FileVersion" "${VERSION}"
VIAddVersionKey "ProductVersion" "${VERSION}"
VIAddVersionKey "LegalCopyright" "© 2026 David Moes & Gerard Grommek · NIXschool.com"
VIAddVersionKey "CompanyName" "NIXschool.com"

!define MUI_ICON "..\src\App\Assets\app.ico"
!define MUI_UNICON "..\src\App\Assets\app.ico"
!define MUI_ABORTWARNING
!define MUI_FINISHPAGE_RUN "$INSTDIR\${EXENAME}"

!insertmacro MUI_PAGE_WELCOME
!insertmacro MUI_PAGE_DIRECTORY
!insertmacro MUI_PAGE_COMPONENTS
!insertmacro MUI_PAGE_INSTFILES
!insertmacro MUI_PAGE_FINISH
!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES
!insertmacro MUI_LANGUAGE "German"
!insertmacro MUI_LANGUAGE "English"

!macro RegisterExt EXT
  WriteRegBin HKLM "Software\Classes\${EXT}\OpenWithProgids" "${PROGID}" ""
!macroend
!macro UnregisterExt EXT
  DeleteRegValue HKLM "Software\Classes\${EXT}\OpenWithProgids" "${PROGID}"
!macroend

Function .onInit
  ${IfNot} ${RunningX64}
    MessageBox MB_ICONSTOP "VirtualDisk Inspector benötigt ein 64-Bit-Windows."
    Abort
  ${EndIf}
  SetRegView 64
FunctionEnd

Function un.onInit
  SetRegView 64
FunctionEnd

Section "Programm" SecMain
  SectionIn RO
  SetOutPath "$INSTDIR"
  File "${DIST}\${EXENAME}"
  File "${DIST}\vdinspect.exe"
  File "..\README.md"
  File "..\THIRD-PARTY-NOTICES.md"
  WriteUninstaller "$INSTDIR\Uninstall.exe"

  CreateDirectory "$SMPROGRAMS\${APPNAME}"
  CreateShortcut "$SMPROGRAMS\${APPNAME}\${APPNAME}.lnk" "$INSTDIR\${EXENAME}"
  CreateShortcut "$SMPROGRAMS\${APPNAME}\Deinstallieren.lnk" "$INSTDIR\Uninstall.exe"

  WriteRegStr HKLM "Software\VirtualDiskInspector" "InstallDir" "$INSTDIR"
  WriteRegStr HKLM "${UNINSTKEY}" "DisplayName" "${APPNAME}"
  WriteRegStr HKLM "${UNINSTKEY}" "DisplayVersion" "${VERSION}"
  WriteRegStr HKLM "${UNINSTKEY}" "Publisher" "NIXschool.com – David Moes & Gerard Grommek"
  WriteRegStr HKLM "${UNINSTKEY}" "URLInfoAbout" "https://nixschool.com"
  WriteRegStr HKLM "${UNINSTKEY}" "HelpLink" "mailto:info@nixschool.com"
  WriteRegStr HKLM "${UNINSTKEY}" "Contact" "info@nixschool.com"
  WriteRegStr HKLM "${UNINSTKEY}" "DisplayIcon" "$INSTDIR\${EXENAME}"
  WriteRegStr HKLM "${UNINSTKEY}" "InstallLocation" "$INSTDIR"
  WriteRegStr HKLM "${UNINSTKEY}" "UninstallString" '"$INSTDIR\Uninstall.exe"'
  WriteRegStr HKLM "${UNINSTKEY}" "QuietUninstallString" '"$INSTDIR\Uninstall.exe" /S'
  WriteRegDWORD HKLM "${UNINSTKEY}" "NoModify" 1
  WriteRegDWORD HKLM "${UNINSTKEY}" "NoRepair" 1
SectionEnd

Section "Im Explorer unter „Öffnen mit“ anbieten (.vmdk, .ova, .ovf, .vhd(x), .vdi, .img, .iso …)" SecAssoc
  WriteRegStr HKLM "Software\Classes\${PROGID}" "" "Virtuelle Festplatte (${APPNAME})"
  WriteRegStr HKLM "Software\Classes\${PROGID}\DefaultIcon" "" '"$INSTDIR\${EXENAME}",0'
  WriteRegStr HKLM "Software\Classes\${PROGID}\shell\open\command" "" '"$INSTDIR\${EXENAME}" "%1"'
  WriteRegStr HKLM "Software\Classes\Applications\${EXENAME}" "FriendlyAppName" "${APPNAME}"
  WriteRegStr HKLM "Software\Classes\Applications\${EXENAME}\shell\open\command" "" '"$INSTDIR\${EXENAME}" "%1"'
  !insertmacro RegisterExt ".vmdk"
  !insertmacro RegisterExt ".ova"
  !insertmacro RegisterExt ".ovf"
  !insertmacro RegisterExt ".vhd"
  !insertmacro RegisterExt ".vhdx"
  !insertmacro RegisterExt ".avhdx"
  !insertmacro RegisterExt ".vdi"
  !insertmacro RegisterExt ".img"
  !insertmacro RegisterExt ".iso"
  !insertmacro RegisterExt ".dmg"
  !insertmacro RegisterExt ".xva"
  System::Call 'shell32::SHChangeNotify(i 0x08000000, i 0, p 0, p 0)'
SectionEnd

Section /o "Desktop-Verknüpfung" SecDesktop
  CreateShortcut "$DESKTOP\${APPNAME}.lnk" "$INSTDIR\${EXENAME}"
SectionEnd

Section "Uninstall"
  Delete "$INSTDIR\${EXENAME}"
  Delete "$INSTDIR\vdinspect.exe"
  Delete "$INSTDIR\README.md"
  Delete "$INSTDIR\THIRD-PARTY-NOTICES.md"
  Delete "$INSTDIR\Uninstall.exe"
  RMDir "$INSTDIR"
  Delete "$SMPROGRAMS\${APPNAME}\${APPNAME}.lnk"
  Delete "$SMPROGRAMS\${APPNAME}\Deinstallieren.lnk"
  RMDir "$SMPROGRAMS\${APPNAME}"
  Delete "$DESKTOP\${APPNAME}.lnk"

  DeleteRegKey HKLM "Software\Classes\${PROGID}"
  DeleteRegKey HKLM "Software\Classes\Applications\${EXENAME}"
  !insertmacro UnregisterExt ".vmdk"
  !insertmacro UnregisterExt ".ova"
  !insertmacro UnregisterExt ".ovf"
  !insertmacro UnregisterExt ".vhd"
  !insertmacro UnregisterExt ".vhdx"
  !insertmacro UnregisterExt ".avhdx"
  !insertmacro UnregisterExt ".vdi"
  !insertmacro UnregisterExt ".img"
  !insertmacro UnregisterExt ".iso"
  !insertmacro UnregisterExt ".dmg"
  !insertmacro UnregisterExt ".xva"
  DeleteRegKey HKLM "Software\VirtualDiskInspector"
  DeleteRegKey HKLM "${UNINSTKEY}"
  System::Call 'shell32::SHChangeNotify(i 0x08000000, i 0, p 0, p 0)'
SectionEnd
