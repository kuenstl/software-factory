import { describe, expect, it, vi } from 'vitest';
import { desktopApp, desktopWindow, offersRealMode, offersSetupAgain } from './desktop';

describe('desktopApp', () => {
  it('desktopApp_WhenTheAppGaveTheWindowOpenSetup_ShouldReturnIt', () => {
    const openSetup = vi.fn();
    desktopApp({ factoryDesktop: { openSetup } })?.openSetup();
    expect(openSetup).toHaveBeenCalledOnce();
  });

  it('desktopApp_WhenInABrowser_ShouldBeNull', () => {
    expect(desktopApp({})).toBeNull();
    expect(desktopApp(undefined)).toBeNull();
  });

  it('desktopApp_WhenFactoryDesktopHasNoOpenSetup_ShouldBeNull', () => {
    expect(desktopApp({ factoryDesktop: { openSetup: 'no' } })).toBeNull();
  });
});

describe('offersRealMode', () => {
  const app = { openSetup: () => {} };

  it('offersRealMode_WhenDemoInsideTheApp_ShouldBeTrue', () => {
    expect(offersRealMode('Demo', app)).toBe(true);
  });

  it('offersRealMode_WhenDemoInABrowser_ShouldBeFalse', () => {
    expect(offersRealMode('Demo', null)).toBe(false);
  });

  it('offersRealMode_WhenAlreadyInRealMode_ShouldBeFalse', () => {
    expect(offersRealMode('Production', app)).toBe(false);
    expect(offersRealMode(undefined, app)).toBe(false);
  });
});

describe('offersSetupAgain', () => {
  const app = { openSetup: () => {} };

  it('offersSetupAgain_WhenRealModeInsideTheApp_ShouldBeTrue', () => {
    expect(offersSetupAgain('Production', app)).toBe(true);
  });

  it('offersSetupAgain_WhenRealModeInABrowser_ShouldBeFalse', () => {
    expect(offersSetupAgain('Production', null)).toBe(false);
  });

  it('offersSetupAgain_WhenInDemoModeOrTheModeIsUnknown_ShouldBeFalse', () => {
    // Demo mode offers "Switch to real mode" instead.
    expect(offersSetupAgain('Demo', app)).toBe(false);
    expect(offersSetupAgain(undefined, app)).toBe(false);
  });
});

describe('desktopWindow', () => {
  const controls = () => ({ minimize: vi.fn(), toggleMaximize: vi.fn(), isMaximized: vi.fn(), close: vi.fn() });

  it('desktopWindow_WhenTheAppGaveTheWindowControls_ShouldReturnThem', () => {
    const window = controls();
    desktopWindow({ factoryDesktop: { window } })?.minimize();
    expect(window.minimize).toHaveBeenCalledOnce();
  });

  it('desktopWindow_WithATeamServer_ShouldNotNeedOpenSetup', () => {
    expect(desktopWindow({ factoryDesktop: { window: controls() } })).not.toBeNull();
    expect(desktopApp({ factoryDesktop: { window: controls() } })).toBeNull();
  });

  it('desktopWindow_WhenInABrowser_ShouldBeNull', () => {
    expect(desktopWindow({})).toBeNull();
    expect(desktopWindow(undefined)).toBeNull();
    expect(desktopWindow({ factoryDesktop: { openSetup: () => {} } })).toBeNull();
  });

  it('desktopWindow_WhenAControlIsMissing_ShouldBeNull', () => {
    const { close: _close, ...withoutClose } = controls();
    expect(desktopWindow({ factoryDesktop: { window: withoutClose } })).toBeNull();
  });
});
