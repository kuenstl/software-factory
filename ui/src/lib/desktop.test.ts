import { describe, expect, it, vi } from 'vitest';
import { desktopApp, offersRealMode } from './desktop';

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
