; The Windows installer of Software Factory (REQ-017 AC1, ADR-4dkg): a white one-click setup in the
; factory's look (DESIGN.md). installer.nsi, our copy of Tauri's template, decides the pages; this
; file, which Tauri includes before them, gives them their look and texts and stops the backend
; before its files are replaced. The bitmaps are drawn by scripts/installer-art.mjs.

; The header's mark sits on the right, where modern Windows setups put their logo.
!define MUI_HEADERIMAGE_RIGHT
; The welcome page's title gets room for three lines instead of being cut at two.
!define MUI_WELCOMEPAGE_TITLE_3LINES
!define MUI_FINISHPAGE_TITLE_3LINES

; The factory's colours: white pages, ink for text, Künstl green for titles, slate for the copyright line.
!define FACTORY_PAGE "FFFFFF"
!define FACTORY_INK "121A16"
!define FACTORY_SLATE "5A6560"
!define FACTORY_GREEN "1F4D3A"
!define MUI_BGCOLOR "${FACTORY_PAGE}"
!define MUI_TEXTCOLOR "${FACTORY_INK}"
!define MUI_INSTFILESPAGE_COLORS "${FACTORY_INK} ${FACTORY_PAGE}"
!define MUI_INSTFILESPAGE_PROGRESSBAR "smooth"

; Windows' own font instead of MS Shell Dlg 8.
SetFont "Segoe UI" 9

; The outer window (title, buttons, copyright line) is white too, not the dialog grey.
!define MUI_CUSTOMFUNCTION_GUIINIT FactoryGuiInit
!define MUI_CUSTOMFUNCTION_UNGUIINIT un.FactoryGuiInit

; The welcome and finish pages' texts, inserted by installer.nsi right before each page, when
; ${VERSION} and ${PRODUCTNAME} are defined.
!macro FACTORY_WELCOME_TEXTS
  !define MUI_WELCOMEPAGE_TITLE "${PRODUCTNAME} ${VERSION}"
  !define MUI_WELCOMEPAGE_TEXT "This installs ${PRODUCTNAME} for you only, in your user folder: no administrator rights needed. Your settings and data stay as they are.$\r$\n$\r$\nClick Install to start."
!macroend

!macro FACTORY_FINISH_TEXTS
  !define MUI_FINISHPAGE_TITLE "${PRODUCTNAME} is installed"
  !define MUI_FINISHPAGE_TEXT "Find it in the Start menu. On its first start it walks you through the setup, and it updates itself when a new version is out."
  !define MUI_FINISHPAGE_RUN_TEXT "Open ${PRODUCTNAME} now"
!macroend

; Paints every label, check box and read-only field of a window white with ink text. Buttons
; keep the system's look; lists are coloured by MUI_INSTFILESPAGE_COLORS.
!macro FACTORY_WHITEN_FUNCTION UN
  Function ${UN}FactoryWhiten
    Exch $0
    Push $1
    Push $2
    SetCtlColors $0 "${FACTORY_INK}" "${FACTORY_PAGE}"
    StrCpy $1 0
    next_child:
      FindWindow $1 "" "" $0 $1
      StrCmp $1 0 done
      System::Call 'user32::GetClassNameW(p r1, w .r2, i 64)'
      StrCmp $2 "Static" paint
      StrCmp $2 "Button" paint
      StrCmp $2 "Edit" paint
      Goto next_child
    paint:
      SetCtlColors $1 "${FACTORY_INK}" "${FACTORY_PAGE}"
      Goto next_child
    done:
    Pop $2
    Pop $1
    Pop $0
  FunctionEnd

  Function ${UN}FactoryGuiInit
    Push $0
    Push $HWNDPARENT
    Call ${UN}FactoryWhiten
    ; The copyright line, where NSIS would name itself (MUI: 1028 its background, 1256 its text).
    GetDlgItem $0 $HWNDPARENT 1028
    SetCtlColors $0 "${FACTORY_SLATE}" "${FACTORY_PAGE}"
    GetDlgItem $0 $HWNDPARENT 1256
    SetCtlColors $0 "${FACTORY_SLATE}" "${FACTORY_PAGE}"
    ; The header's title and subtitle stay on the header's white (MUI_BGCOLOR).
    Pop $0
  FunctionEnd

  ; The page inside the outer window (a #32770 dialog), with what is on it.
  Function ${UN}FactoryWhitePage
    Push $0
    FindWindow $0 "#32770" "" $HWNDPARENT
    Push $0
    Call ${UN}FactoryWhiten
    Pop $0
  FunctionEnd

  Function ${UN}FactoryInstFilesShow
    Call ${UN}FactoryWhitePage
  FunctionEnd
!macroend
!insertmacro FACTORY_WHITEN_FUNCTION ""
!insertmacro FACTORY_WHITEN_FUNCTION "un."

; The welcome page offers to install at once: its "Next" reads "Install". Its title is in Künstl
; green, as headings are in the app. Inserted by installer.nsi after the welcome page, which
; declares $mui.WelcomePage.Title.
!macro FACTORY_WELCOME_FUNCTIONS
  Function FactoryWelcomeShow
    Push $0
    GetDlgItem $0 $HWNDPARENT 1
    SendMessage $0 ${WM_SETTEXT} 0 "STR:$(^InstallBtn)"
    SetCtlColors $mui.WelcomePage.Title "${FACTORY_GREEN}" "${FACTORY_PAGE}"
    Pop $0
  FunctionEnd
!macroend

; The finish page: its title in green too, and no "Back" to an installation that is done.
!macro FACTORY_FINISH_FUNCTIONS
  Function FactoryFinishShow
    Push $0
    GetDlgItem $0 $HWNDPARENT 3
    ShowWindow $0 ${SW_HIDE}
    SetCtlColors $mui.FinishPage.Title "${FACTORY_GREEN}" "${FACTORY_PAGE}"
    Pop $0
  FunctionEnd
!macroend

; The uninstaller's confirmation page: Tauri's "Delete the application data" check box, then white.
Function un.FactoryConfirmShow
  Call un.ConfirmShow
  Call un.FactoryWhitePage
FunctionEnd

; The backend runs on, detached from the app (ADR-0038), and holds its files open. Before they are
; replaced or removed, the app and then the backend are closed: with a question when someone runs
; the installer, without one in an update from the app (passive), which stopped the backend
; already. Only then are the backend's files of an earlier version removed, so that none it no
; longer ships stays behind. Settings and data live elsewhere (%LOCALAPPDATA%\SoftwareFactory).
!macro NSIS_HOOK_PREINSTALL
  !insertmacro CheckIfAppIsRunning "$INSTDIR\${MAINBINARYNAME}.exe" "${PRODUCTNAME}"
  !insertmacro CheckIfAppIsRunning "$INSTDIR\factory-backend.exe" "The ${PRODUCTNAME} backend"
  RMDir /r "$INSTDIR\backend"
!macroend

!macro NSIS_HOOK_PREUNINSTALL
  !insertmacro CheckIfAppIsRunning "$INSTDIR\${MAINBINARYNAME}.exe" "${PRODUCTNAME}"
  !insertmacro CheckIfAppIsRunning "$INSTDIR\factory-backend.exe" "The ${PRODUCTNAME} backend"
!macroend
