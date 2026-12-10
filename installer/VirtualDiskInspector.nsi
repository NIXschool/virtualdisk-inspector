; NSIS installer for VirtualDisk Inspector (built on Linux/WSL with makensis, see build.sh)
Unicode true
!include "MUI2.nsh"
!include "x64.nsh"
!include "LogicLib.nsh"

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
!define MUI_LANGDLL_REGISTRY_ROOT HKLM
!define MUI_LANGDLL_REGISTRY_KEY "Software\VirtualDiskInspector"
!define MUI_LANGDLL_REGISTRY_VALUENAME "InstallerLanguage"
!define MUI_FINISHPAGE_RUN "$INSTDIR\${EXENAME}"

; Update of an existing installation: same folder, same components, no disclaimer/directory/component pages again.
Var OldVersion
Var WelcomeText
!define MUI_WELCOMEPAGE_TEXT "$WelcomeText"
!insertmacro MUI_PAGE_WELCOME
!define MUI_PAGE_CUSTOMFUNCTION_PRE SkipIfUpdate
!insertmacro MUI_PAGE_LICENSE $(DisclaimerFile)
!define MUI_PAGE_CUSTOMFUNCTION_PRE SkipIfUpdate
!insertmacro MUI_PAGE_DIRECTORY
!define MUI_PAGE_CUSTOMFUNCTION_PRE SkipIfUpdate
!insertmacro MUI_PAGE_COMPONENTS
!insertmacro MUI_PAGE_INSTFILES
!insertmacro MUI_PAGE_FINISH
!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES
!define MUI_LANGDLL_ALLLANGUAGES
!insertmacro MUI_LANGUAGE "English"
!insertmacro MUI_LANGUAGE "German"
!insertmacro MUI_LANGUAGE "French"
!insertmacro MUI_LANGUAGE "Spanish"
!insertmacro MUI_LANGUAGE "Italian"
!insertmacro MUI_LANGUAGE "Greek"
!insertmacro MUI_RESERVEFILE_LANGDLL

LicenseLangString DisclaimerFile ${LANG_ENGLISH} "disclaimer\en.txt"
LicenseLangString DisclaimerFile ${LANG_GERMAN} "disclaimer\de.txt"
LicenseLangString DisclaimerFile ${LANG_FRENCH} "disclaimer\fr.txt"
LicenseLangString DisclaimerFile ${LANG_SPANISH} "disclaimer\es.txt"
LicenseLangString DisclaimerFile ${LANG_ITALIAN} "disclaimer\it.txt"
LicenseLangString DisclaimerFile ${LANG_GREEK} "disclaimer\el.txt"

LangString SecMainName ${LANG_ENGLISH} "Program"
LangString SecMainName ${LANG_GERMAN} "Programm"
LangString SecMainName ${LANG_FRENCH} "Programme"
LangString SecMainName ${LANG_SPANISH} "Programa"
LangString SecMainName ${LANG_ITALIAN} "Programma"
LangString SecMainName ${LANG_GREEK} "Πρόγραμμα"
LangString SecAssocName ${LANG_ENGLISH} "Offer in Explorer: right-click menu and “Open with” (disk images and archives: .vmdk, .vhd(x), .qcow2, .iso, .zip, .7z, .rar, .tar.gz …)"
LangString SecAssocName ${LANG_GERMAN} "Im Explorer anbieten: Rechtsklick-Menü und „Öffnen mit“ (Disk-Images und Archive: .vmdk, .vhd(x), .qcow2, .iso, .zip, .7z, .rar, .tar.gz …)"
LangString SecAssocName ${LANG_FRENCH} "Proposer dans l'Explorateur : menu contextuel et « Ouvrir avec » (.vmdk, .vhd(x), .qcow2, .iso, .zip, .7z, .rar, .tar.gz …)"
LangString SecAssocName ${LANG_SPANISH} "Ofrecer en el Explorador: menú contextual y «Abrir con» (.vmdk, .vhd(x), .qcow2, .iso, .zip, .7z, .rar, .tar.gz …)"
LangString SecAssocName ${LANG_ITALIAN} "Proponi in Esplora file: menu contestuale e “Apri con” (.vmdk, .vhd(x), .qcow2, .iso, .zip, .7z, .rar, .tar.gz …)"
LangString SecAssocName ${LANG_GREEK} "Εμφάνιση στην Εξερεύνηση: μενού δεξιού κλικ και «Άνοιγμα με» (.vmdk, .vhd(x), .qcow2, .iso, .zip, .7z, .rar, .tar.gz …)"
LangString SecDesktopName ${LANG_ENGLISH} "Desktop shortcut"
LangString SecDesktopName ${LANG_GERMAN} "Desktop-Verknüpfung"
LangString SecDesktopName ${LANG_FRENCH} "Raccourci sur le bureau"
LangString SecDesktopName ${LANG_SPANISH} "Acceso directo en el escritorio"
LangString SecDesktopName ${LANG_ITALIAN} "Collegamento sul desktop"
LangString SecDesktopName ${LANG_GREEK} "Συντόμευση στην επιφάνεια εργασίας"
LangString UninstallLink ${LANG_ENGLISH} "Uninstall"
LangString UninstallLink ${LANG_GERMAN} "Deinstallieren"
LangString UninstallLink ${LANG_FRENCH} "Désinstaller"
LangString UninstallLink ${LANG_SPANISH} "Desinstalar"
LangString UninstallLink ${LANG_ITALIAN} "Disinstalla"
LangString UninstallLink ${LANG_GREEK} "Απεγκατάσταση"
LangString Need64 ${LANG_ENGLISH} "VirtualDisk Inspector requires 64-bit Windows."
LangString Need64 ${LANG_GERMAN} "VirtualDisk Inspector benötigt ein 64-Bit-Windows."
LangString Need64 ${LANG_FRENCH} "VirtualDisk Inspector nécessite Windows 64 bits."
LangString Need64 ${LANG_SPANISH} "VirtualDisk Inspector requiere Windows de 64 bits."
LangString Need64 ${LANG_ITALIAN} "VirtualDisk Inspector richiede Windows a 64 bit."
LangString Need64 ${LANG_GREEK} "Το VirtualDisk Inspector απαιτεί Windows 64 bit."

LangString UpdateWelcome ${LANG_ENGLISH} "Setup will update VirtualDisk Inspector from version $OldVersion to ${VERSION}. Folder, settings and your choices are kept.$\r$\n$\r$\nPlease close VirtualDisk Inspector if it is running. Click Next to continue."
LangString UpdateWelcome ${LANG_GERMAN} "VirtualDisk Inspector wird von Version $OldVersion auf ${VERSION} aktualisiert. Ordner, Einstellungen und Ihre Auswahl bleiben erhalten.$\r$\n$\r$\nBitte schließen Sie VirtualDisk Inspector, falls es läuft. Klicken Sie auf Weiter, um fortzufahren."
LangString UpdateWelcome ${LANG_FRENCH} "VirtualDisk Inspector va être mis à jour de la version $OldVersion vers ${VERSION}. Le dossier, les paramètres et vos choix sont conservés.$\r$\n$\r$\nVeuillez fermer VirtualDisk Inspector s'il est ouvert. Cliquez sur Suivant pour continuer."
LangString UpdateWelcome ${LANG_SPANISH} "VirtualDisk Inspector se actualizará de la versión $OldVersion a ${VERSION}. Se conservan la carpeta, la configuración y sus elecciones.$\r$\n$\r$\nCierre VirtualDisk Inspector si está en ejecución. Haga clic en Siguiente para continuar."
LangString UpdateWelcome ${LANG_ITALIAN} "VirtualDisk Inspector verrà aggiornato dalla versione $OldVersion alla ${VERSION}. Cartella, impostazioni e scelte vengono mantenute.$\r$\n$\r$\nChiudi VirtualDisk Inspector se è in esecuzione. Fai clic su Avanti per continuare."
LangString UpdateWelcome ${LANG_GREEK} "Το VirtualDisk Inspector θα ενημερωθεί από την έκδοση $OldVersion στην ${VERSION}. Ο φάκελος, οι ρυθμίσεις και οι επιλογές σας διατηρούνται.$\r$\n$\r$\nΚλείστε το VirtualDisk Inspector αν εκτελείται. Πατήστε Επόμενο για να συνεχίσετε."
LangString CloseApp ${LANG_ENGLISH} "VirtualDisk Inspector is still running. Please close it and click Retry."
LangString CloseApp ${LANG_GERMAN} "VirtualDisk Inspector läuft noch. Bitte schließen und auf Wiederholen klicken."
LangString CloseApp ${LANG_FRENCH} "VirtualDisk Inspector est encore ouvert. Veuillez le fermer puis cliquer sur Réessayer."
LangString CloseApp ${LANG_SPANISH} "VirtualDisk Inspector sigue en ejecución. Ciérrelo y haga clic en Reintentar."
LangString CloseApp ${LANG_ITALIAN} "VirtualDisk Inspector è ancora in esecuzione. Chiudilo e fai clic su Riprova."
LangString CloseApp ${LANG_GREEK} "Το VirtualDisk Inspector εκτελείται ακόμη. Κλείστε το και πατήστε Επανάληψη."
LangString Win11Menu ${LANG_ENGLISH} "Registering the Windows 11 context menu …"
LangString Win11Menu ${LANG_GERMAN} "Registriere das Windows-11-Kontextmenü …"
LangString Win11Menu ${LANG_FRENCH} "Enregistrement du menu contextuel de Windows 11 …"
LangString Win11Menu ${LANG_SPANISH} "Registrando el menú contextual de Windows 11…"
LangString Win11Menu ${LANG_ITALIAN} "Registrazione del menu contestuale di Windows 11 …"
LangString Win11Menu ${LANG_GREEK} "Καταχώριση του μενού περιβάλλοντος των Windows 11 …"
LangString Win11MenuFailed ${LANG_ENGLISH} "Windows 11 context menu could not be registered – the entries remain available under “Show more options”."
LangString Win11MenuFailed ${LANG_GERMAN} "Windows-11-Kontextmenü konnte nicht registriert werden – die Einträge bleiben unter „Weitere Optionen anzeigen“ verfügbar."
LangString Win11MenuFailed ${LANG_FRENCH} "Le menu contextuel de Windows 11 n'a pas pu être enregistré – les entrées restent disponibles sous « Afficher plus d'options »."
LangString Win11MenuFailed ${LANG_SPANISH} "No se pudo registrar el menú contextual de Windows 11; las entradas siguen disponibles en «Mostrar más opciones»."
LangString Win11MenuFailed ${LANG_ITALIAN} "Impossibile registrare il menu contestuale di Windows 11 – le voci restano disponibili in «Mostra altre opzioni»."
LangString Win11MenuFailed ${LANG_GREEK} "Δεν ήταν δυνατή η καταχώριση του μενού των Windows 11 – οι καταχωρίσεις παραμένουν στο «Εμφάνιση περισσότερων επιλογών»."
LangString CtxOpen ${LANG_ENGLISH} "Open"
LangString CtxOpen ${LANG_GERMAN} "Öffnen"
LangString CtxOpen ${LANG_FRENCH} "Ouvrir"
LangString CtxOpen ${LANG_SPANISH} "Abrir"
LangString CtxOpen ${LANG_ITALIAN} "Apri"
LangString CtxOpen ${LANG_GREEK} "Άνοιγμα"
LangString CtxExtractTo ${LANG_ENGLISH} "Extract to…"
LangString CtxExtractTo ${LANG_GERMAN} "Entpacken nach…"
LangString CtxExtractTo ${LANG_FRENCH} "Extraire vers…"
LangString CtxExtractTo ${LANG_SPANISH} "Extraer en…"
LangString CtxExtractTo ${LANG_ITALIAN} "Estrai in…"
LangString CtxExtractTo ${LANG_GREEK} "Εξαγωγή σε…"
LangString CtxExtractHere ${LANG_ENGLISH} "Extract to folder next to it"
LangString CtxExtractHere ${LANG_GERMAN} "In Ordner daneben entpacken"
LangString CtxExtractHere ${LANG_FRENCH} "Extraire dans un dossier à côté"
LangString CtxExtractHere ${LANG_SPANISH} "Extraer en una carpeta al lado"
LangString CtxExtractHere ${LANG_ITALIAN} "Estrai in una cartella accanto"
LangString CtxExtractHere ${LANG_GREEK} "Εξαγωγή σε φάκελο δίπλα"
LangString CtxCompare ${LANG_ENGLISH} "Compare with…"
LangString CtxCompare ${LANG_GERMAN} "Vergleichen mit…"
LangString CtxCompare ${LANG_FRENCH} "Comparer avec…"
LangString CtxCompare ${LANG_SPANISH} "Comparar con…"
LangString CtxCompare ${LANG_ITALIAN} "Confronta con…"
LangString CtxCompare ${LANG_GREEK} "Σύγκριση με…"

; "Open with" entry plus the right-click submenu "VirtualDisk Inspector" (SystemFileAssociations: independent of the
; program that owns the extension; Windows 11 shows it under "Show more options").
!define CTXKEY "shell\VirtualDiskInspector"
!macro RegisterExt EXT
  WriteRegBin HKLM "Software\Classes\${EXT}\OpenWithProgids" "${PROGID}" ""
  WriteRegStr HKLM "Software\Classes\SystemFileAssociations\${EXT}\${CTXKEY}" "MUIVerb" "${APPNAME}"
  WriteRegStr HKLM "Software\Classes\SystemFileAssociations\${EXT}\${CTXKEY}" "Icon" '"$INSTDIR\${EXENAME}",0'
  WriteRegStr HKLM "Software\Classes\SystemFileAssociations\${EXT}\${CTXKEY}" "SubCommands" ""
  WriteRegStr HKLM "Software\Classes\SystemFileAssociations\${EXT}\${CTXKEY}\shell\1open" "MUIVerb" "$(CtxOpen)"
  WriteRegStr HKLM "Software\Classes\SystemFileAssociations\${EXT}\${CTXKEY}\shell\1open\command" "" '"$INSTDIR\${EXENAME}" "%1"'
  WriteRegStr HKLM "Software\Classes\SystemFileAssociations\${EXT}\${CTXKEY}\shell\2extractTo" "MUIVerb" "$(CtxExtractTo)"
  WriteRegDWORD HKLM "Software\Classes\SystemFileAssociations\${EXT}\${CTXKEY}\shell\2extractTo" "CommandFlags" 0x20
  WriteRegStr HKLM "Software\Classes\SystemFileAssociations\${EXT}\${CTXKEY}\shell\2extractTo\command" "" '"$INSTDIR\${EXENAME}" --extract-to "%1"'
  WriteRegStr HKLM "Software\Classes\SystemFileAssociations\${EXT}\${CTXKEY}\shell\3extractHere" "MUIVerb" "$(CtxExtractHere)"
  WriteRegStr HKLM "Software\Classes\SystemFileAssociations\${EXT}\${CTXKEY}\shell\3extractHere\command" "" '"$INSTDIR\${EXENAME}" --extract-here "%1"'
  WriteRegStr HKLM "Software\Classes\SystemFileAssociations\${EXT}\${CTXKEY}\shell\4compare" "MUIVerb" "$(CtxCompare)"
  WriteRegDWORD HKLM "Software\Classes\SystemFileAssociations\${EXT}\${CTXKEY}\shell\4compare" "CommandFlags" 0x20
  WriteRegStr HKLM "Software\Classes\SystemFileAssociations\${EXT}\${CTXKEY}\shell\4compare\command" "" '"$INSTDIR\${EXENAME}" --compare-with "%1"'
!macroend
; Classic submenu only (HKLM and the per-user one of the portable version), used when the Windows 11 package is active:
; Explorer would otherwise show the packaged entry and the classic one twice under "Show more options".
!macro RemoveClassicMenu EXT
  DeleteRegKey HKLM "Software\Classes\SystemFileAssociations\${EXT}\${CTXKEY}"
  DeleteRegKey HKCU "Software\Classes\SystemFileAssociations\${EXT}\${CTXKEY}"
!macroend
!macro UnregisterExt EXT
  DeleteRegValue HKLM "Software\Classes\${EXT}\OpenWithProgids" "${PROGID}"
  DeleteRegKey HKLM "Software\Classes\SystemFileAssociations\${EXT}\${CTXKEY}"
!macroend

; Language of the app ("UiLanguage", written by VirtualDisk Inspector) -> NSIS language id in $0 (empty if unknown),
; falling back to the language chosen at the previous installation.
!macro AppLanguageToId
  StrCpy $0 ""
  ReadRegStr $1 HKCU "Software\VirtualDiskInspector" "UiLanguage"
  ${If} $1 == "en"
    StrCpy $0 ${LANG_ENGLISH}
  ${ElseIf} $1 == "de"
    StrCpy $0 ${LANG_GERMAN}
  ${ElseIf} $1 == "fr"
    StrCpy $0 ${LANG_FRENCH}
  ${ElseIf} $1 == "es"
    StrCpy $0 ${LANG_SPANISH}
  ${ElseIf} $1 == "it"
    StrCpy $0 ${LANG_ITALIAN}
  ${ElseIf} $1 == "el"
    StrCpy $0 ${LANG_GREEK}
  ${EndIf}
  ${If} $0 == ""
    ReadRegStr $0 HKLM "${MUI_LANGDLL_REGISTRY_KEY}" "${MUI_LANGDLL_REGISTRY_VALUENAME}"
  ${EndIf}
!macroend


Function SkipIfUpdate
  ${If} $OldVersion != ""
    Abort
  ${EndIf}
FunctionEnd

Function un.onInit
  SetRegView 64
  !insertmacro AppLanguageToId
  ${If} $0 != ""
    StrCpy $LANGUAGE $0
  ${EndIf}
  ; otherwise NSIS uses the Windows display language – never ask
FunctionEnd

; The running program locks its EXE: ask to close it instead of failing with a cryptic error.
!macro EnsureNotRunning FILE
  ClearErrors
  ${If} ${FileExists} "${FILE}"
    ${Do}
      ClearErrors
      FileOpen $2 "${FILE}" a
      ${IfNot} ${Errors}
        FileClose $2
        ${Break}
      ${EndIf}
      MessageBox MB_RETRYCANCEL|MB_ICONEXCLAMATION "$(CloseApp)" IDRETRY +2
      Abort
    ${Loop}
  ${EndIf}
!macroend

Section "$(SecMainName)" SecMain
  SectionIn RO
  SetOutPath "$INSTDIR"
  !insertmacro EnsureNotRunning "$INSTDIR\${EXENAME}"
  File "${DIST}\${EXENAME}"
  File "${DIST}\vdinspect.exe"
!ifdef SHELLPKG
  ; Windows 11 context menu (signed sparse package + IExplorerCommand DLL). The DLL may still be loaded by Explorer
  ; during an update: a loaded DLL can be renamed. The old copy is removed by the next update or the uninstaller –
  ; no restart needed (Delete /REBOOTOK would ask for one just to clean up a stale file).
  Delete "$INSTDIR\VdiContextMenu.dll.old"
  ${If} ${FileExists} "$INSTDIR\VdiContextMenu.dll"
    Rename "$INSTDIR\VdiContextMenu.dll" "$INSTDIR\VdiContextMenu.dll.old"
  ${EndIf}
  File "${DIST}\win-shell\VdiContextMenu.dll"
  File "${DIST}\win-shell\VirtualDiskInspector-shell.msix"
  File "${DIST}\win-shell\vdinspect.cer"
  File "shell-register.ps1"
!endif
  File "..\README.md"
  File "..\README.de.md"
  File "..\LICENSE"
  File "..\THIRD-PARTY-NOTICES.md"
  File "..\DISCLAIMER.md"
  WriteUninstaller "$INSTDIR\Uninstall.exe"

  CreateDirectory "$SMPROGRAMS\${APPNAME}"
  CreateShortcut "$SMPROGRAMS\${APPNAME}\${APPNAME}.lnk" "$INSTDIR\${EXENAME}"
  CreateShortcut "$SMPROGRAMS\${APPNAME}\$(UninstallLink).lnk" "$INSTDIR\Uninstall.exe"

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

Section "$(SecAssocName)" SecAssoc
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
  !insertmacro RegisterExt ".qcow2"
  !insertmacro RegisterExt ".qcow"
  !insertmacro RegisterExt ".img"
  !insertmacro RegisterExt ".iso"
  !insertmacro RegisterExt ".dmg"
  !insertmacro RegisterExt ".xva"
  !insertmacro RegisterExt ".vma"
  !insertmacro RegisterExt ".zip"
  !insertmacro RegisterExt ".7z"
  !insertmacro RegisterExt ".rar"
  !insertmacro RegisterExt ".tar"
  !insertmacro RegisterExt ".tgz"
  !insertmacro RegisterExt ".gz"
  !insertmacro RegisterExt ".tbz"
  !insertmacro RegisterExt ".tbz2"
  !insertmacro RegisterExt ".bz2"
  !insertmacro RegisterExt ".txz"
  !insertmacro RegisterExt ".xz"
  !insertmacro RegisterExt ".tzst"
  !insertmacro RegisterExt ".zst"
!ifdef SHELLPKG
  ; Windows 11 (build 22000+): entry directly in the new context menu, without "Show more options".
  ; Self-signed package: its certificate is trusted for app packages only (store "Trusted People").
  ReadRegStr $1 HKLM "SOFTWARE\Microsoft\Windows NT\CurrentVersion" "CurrentBuildNumber"
  ${If} $1 >= 22000
    DetailPrint "$(Win11Menu)"
    nsExec::ExecToLog 'certutil -f -addstore TrustedPeople "$INSTDIR\vdinspect.cer"'
    Pop $0
    nsExec::ExecToLog 'powershell.exe -NoProfile -ExecutionPolicy Bypass -File "$INSTDIR\shell-register.ps1" -Msix "$INSTDIR\VirtualDiskInspector-shell.msix" -Dir "$INSTDIR"'
    Pop $0
    ${If} $0 != 0
      DetailPrint "$(Win11MenuFailed)"
    ${Else}
      !insertmacro RemoveClassicMenu ".vmdk"
      !insertmacro RemoveClassicMenu ".ova"
      !insertmacro RemoveClassicMenu ".ovf"
      !insertmacro RemoveClassicMenu ".vhd"
      !insertmacro RemoveClassicMenu ".vhdx"
      !insertmacro RemoveClassicMenu ".avhdx"
      !insertmacro RemoveClassicMenu ".vdi"
      !insertmacro RemoveClassicMenu ".qcow2"
      !insertmacro RemoveClassicMenu ".qcow"
      !insertmacro RemoveClassicMenu ".img"
      !insertmacro RemoveClassicMenu ".iso"
      !insertmacro RemoveClassicMenu ".dmg"
      !insertmacro RemoveClassicMenu ".xva"
      !insertmacro RemoveClassicMenu ".vma"
      !insertmacro RemoveClassicMenu ".zip"
      !insertmacro RemoveClassicMenu ".7z"
      !insertmacro RemoveClassicMenu ".rar"
      !insertmacro RemoveClassicMenu ".tar"
      !insertmacro RemoveClassicMenu ".tgz"
      !insertmacro RemoveClassicMenu ".gz"
      !insertmacro RemoveClassicMenu ".tbz"
      !insertmacro RemoveClassicMenu ".tbz2"
      !insertmacro RemoveClassicMenu ".bz2"
      !insertmacro RemoveClassicMenu ".txz"
      !insertmacro RemoveClassicMenu ".xz"
      !insertmacro RemoveClassicMenu ".tzst"
      !insertmacro RemoveClassicMenu ".zst"
    ${EndIf}
  ${EndIf}
!endif
  System::Call 'shell32::SHChangeNotify(i 0x08000000, i 0, p 0, p 0)'
SectionEnd

Section /o "$(SecDesktopName)" SecDesktop
  CreateShortcut "$DESKTOP\${APPNAME}.lnk" "$INSTDIR\${EXENAME}"
SectionEnd

Section "Uninstall"
  !insertmacro EnsureNotRunning "$INSTDIR\${EXENAME}"
  ; Windows 11 context menu package and its certificate
  nsExec::ExecToLog 'powershell.exe -NoProfile -ExecutionPolicy Bypass -Command "Get-AppxPackage -Name NIXschool.VirtualDiskInspector | Remove-AppxPackage"'
  Pop $0
  nsExec::ExecToLog 'certutil -delstore TrustedPeople "NIXschool VirtualDisk Inspector"'
  Pop $0
  Delete /REBOOTOK "$INSTDIR\VdiContextMenu.dll"
  Delete "$INSTDIR\VdiContextMenu.dll.old"
  Delete "$INSTDIR\shell-register.ps1"
  Delete "$INSTDIR\VirtualDiskInspector-shell.msix"
  Delete "$INSTDIR\vdinspect.cer"
  Delete "$INSTDIR\${EXENAME}"
  Delete "$INSTDIR\vdinspect.exe"
  Delete "$INSTDIR\README.md"
  Delete "$INSTDIR\README.de.md"
  Delete "$INSTDIR\LICENSE"
  Delete "$INSTDIR\THIRD-PARTY-NOTICES.md"
  Delete "$INSTDIR\DISCLAIMER.md"
  Delete "$INSTDIR\Uninstall.exe"
  RMDir "$INSTDIR"
  Delete "$SMPROGRAMS\${APPNAME}\${APPNAME}.lnk"
  Delete "$SMPROGRAMS\${APPNAME}\*.lnk"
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
  !insertmacro UnregisterExt ".qcow2"
  !insertmacro UnregisterExt ".qcow"
  !insertmacro UnregisterExt ".img"
  !insertmacro UnregisterExt ".iso"
  !insertmacro UnregisterExt ".dmg"
  !insertmacro UnregisterExt ".xva"
  !insertmacro UnregisterExt ".vma"
  !insertmacro UnregisterExt ".zip"
  !insertmacro UnregisterExt ".7z"
  !insertmacro UnregisterExt ".rar"
  !insertmacro UnregisterExt ".tar"
  !insertmacro UnregisterExt ".tgz"
  !insertmacro UnregisterExt ".gz"
  !insertmacro UnregisterExt ".tbz"
  !insertmacro UnregisterExt ".tbz2"
  !insertmacro UnregisterExt ".bz2"
  !insertmacro UnregisterExt ".txz"
  !insertmacro UnregisterExt ".xz"
  !insertmacro UnregisterExt ".tzst"
  !insertmacro UnregisterExt ".zst"
  !insertmacro RemoveClassicMenu ".vmdk"
  !insertmacro RemoveClassicMenu ".ova"
  !insertmacro RemoveClassicMenu ".ovf"
  !insertmacro RemoveClassicMenu ".vhd"
  !insertmacro RemoveClassicMenu ".vhdx"
  !insertmacro RemoveClassicMenu ".avhdx"
  !insertmacro RemoveClassicMenu ".vdi"
  !insertmacro RemoveClassicMenu ".qcow2"
  !insertmacro RemoveClassicMenu ".qcow"
  !insertmacro RemoveClassicMenu ".img"
  !insertmacro RemoveClassicMenu ".iso"
  !insertmacro RemoveClassicMenu ".dmg"
  !insertmacro RemoveClassicMenu ".xva"
  !insertmacro RemoveClassicMenu ".vma"
  !insertmacro RemoveClassicMenu ".zip"
  !insertmacro RemoveClassicMenu ".7z"
  !insertmacro RemoveClassicMenu ".rar"
  !insertmacro RemoveClassicMenu ".tar"
  !insertmacro RemoveClassicMenu ".tgz"
  !insertmacro RemoveClassicMenu ".gz"
  !insertmacro RemoveClassicMenu ".tbz"
  !insertmacro RemoveClassicMenu ".tbz2"
  !insertmacro RemoveClassicMenu ".bz2"
  !insertmacro RemoveClassicMenu ".txz"
  !insertmacro RemoveClassicMenu ".xz"
  !insertmacro RemoveClassicMenu ".tzst"
  !insertmacro RemoveClassicMenu ".zst"
  DeleteRegKey HKLM "Software\VirtualDiskInspector"
  DeleteRegKey HKLM "${UNINSTKEY}"
  System::Call 'shell32::SHChangeNotify(i 0x08000000, i 0, p 0, p 0)'
SectionEnd

; after the sections: uses their ids
Function .onInit
  ${IfNot} ${RunningX64}
    MessageBox MB_ICONSTOP "$(Need64)"
    Abort
  ${EndIf}
  ; 64-bit registry view before anything is read (the language and the installation are stored there)
  SetRegView 64
  ReadRegStr $OldVersion HKLM "${UNINSTKEY}" "DisplayVersion"
  ; InstallDirRegKey is evaluated before SetRegView 64 and would miss the folder: read it here
  ReadRegStr $1 HKLM "Software\VirtualDiskInspector" "InstallDir"
  ${If} $1 == ""
    ReadRegStr $1 HKLM "${UNINSTKEY}" "InstallLocation"
  ${EndIf}
  ${If} $1 != ""
    StrCpy $INSTDIR $1
  ${EndIf}
  !insertmacro AppLanguageToId
  ${If} $0 != ""
    StrCpy $LANGUAGE $0 ; known language: do not ask again
  ${Else}
    !insertmacro MUI_LANGDLL_DISPLAY
  ${EndIf}
  ${If} $OldVersion != ""
    StrCpy $WelcomeText "$(UpdateWelcome)"
    ; keep the previous choices
    ${If} ${FileExists} "$DESKTOP\${APPNAME}.lnk"
      SectionSetFlags ${SecDesktop} ${SF_SELECTED}
    ${EndIf}
    ReadRegStr $1 HKLM "Software\Classes\${PROGID}" ""
    ${If} $1 == ""
      SectionSetFlags ${SecAssoc} 0
    ${EndIf}
  ${Else}
    StrCpy $WelcomeText "$(MUI_TEXT_WELCOME_INFO_TEXT)"
  ${EndIf}
FunctionEnd
