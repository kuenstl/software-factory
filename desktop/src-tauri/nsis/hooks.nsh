; Look of the Windows installer (REQ-017 AC1). Tauri includes this file before the MUI2 pages
; are inserted, so the MUI_* settings here reach every page. The bitmaps are drawn by
; scripts/installer-art.mjs.

; The header's mark sits on the right, where modern Windows setups put their logo.
!define MUI_HEADERIMAGE_RIGHT
; The welcome page's title gets room for three lines instead of being cut at two.
!define MUI_WELCOMEPAGE_TITLE_3LINES
!define MUI_FINISHPAGE_TITLE_3LINES
