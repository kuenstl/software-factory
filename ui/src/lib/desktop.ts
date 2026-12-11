// What the desktop app gives the factory's window (REQ-017 AC5.6, ADR-0056). The app adds
// `window.factoryDesktop` with an initialisation script; a browser has none, so the UI offers
// "Switch to real mode" only inside the app.

/** The app's side of the factory's window: `openSetup` opens the first-run wizard. */
export interface DesktopApp {
  openSetup(): void;
}

declare global {
  interface Window {
    factoryDesktop?: DesktopApp;
  }
}

/** The desktop app around this page, or null in a browser. */
export function desktopApp(scope: { factoryDesktop?: unknown } | undefined = typeof window === 'undefined' ? undefined : window): DesktopApp | null {
  const app = scope?.factoryDesktop as Partial<DesktopApp> | undefined;
  return typeof app?.openSetup === 'function' ? (app as DesktopApp) : null;
}

/** Whether to offer "Switch to real mode": in demo mode, inside the desktop app. */
export function offersRealMode(mode: string | undefined, app: DesktopApp | null): app is DesktopApp {
  return mode === 'Demo' && app !== null;
}
