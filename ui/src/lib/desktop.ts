// What the desktop app gives the factory's window (REQ-017 AC5.6, AC10, ADR-0057, ADR-0070). The
// app adds `window.factoryDesktop` with an initialisation script; a browser has none, so the UI
// offers "Switch to real mode" and draws its own title bar only inside the app.

/** The app's side of the factory's window: `openSetup` opens the first-run wizard. */
export interface DesktopApp {
  openSetup(): void;
}

/** The app's window, which has no system title bar: the UI's title bar calls these (AC10). */
export interface DesktopWindow {
  minimize(): Promise<void>;
  toggleMaximize(): Promise<void>;
  isMaximized(): Promise<boolean>;
  /** Asks "Hide" or "Quit" (AC9). */
  close(): Promise<void>;
}

declare global {
  interface Window {
    factoryDesktop?: DesktopApp & { window?: DesktopWindow };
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

/**
 * Whether to offer "Run setup again": in real mode, inside the desktop app, so the wizard can be
 * reopened from the window when the desktop shows no tray (REQ-017 AC5.6).
 */
export function offersSetupAgain(mode: string | undefined, app: DesktopApp | null): app is DesktopApp {
  return mode !== undefined && mode !== 'Demo' && app !== null;
}

/** The app's window controls for the UI's title bar, or null in a browser (AC10). */
export function desktopWindow(scope: { factoryDesktop?: unknown } | undefined = typeof window === 'undefined' ? undefined : window): DesktopWindow | null {
  const controls = (scope?.factoryDesktop as { window?: Partial<DesktopWindow> } | undefined)?.window;
  const complete = (['minimize', 'toggleMaximize', 'isMaximized', 'close'] as const).every((name) => typeof controls?.[name] === 'function');
  return complete ? (controls as DesktopWindow) : null;
}
