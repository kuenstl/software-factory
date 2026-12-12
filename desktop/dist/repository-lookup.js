// The wizard's question to git whether a repository answers at the address (REQ-017 AC5.2,
// ADR-nqp9). The app's probe_repository command runs the backend's `setup reach`; this file only
// decides when to ask and which answer may be shown: it waits until typing stops and drops an
// answer for an address that is no longer the one asked for. desktop/test/repository-lookup.test.mjs
// tests it.
'use strict';

(function (root) {
  /**
   * @param {(address: string) => Promise<{ answer: string, detail?: string }>} probe Asks git, e.g. through probe_repository.
   * @param {(address: string, answer: { answer: string, detail?: string }) => void} show Gets the answer for the latest address only.
   * @param {{ delay?: number, setTimer?: typeof setTimeout, clearTimer?: typeof clearTimeout }} [options]
   */
  function createRepositoryLookup(probe, show, options = {}) {
    const delay = options.delay ?? 600;
    const setTimer = options.setTimer ?? setTimeout;
    const clearTimer = options.clearTimer ?? clearTimeout;
    let latest = 0;
    let timer = null;

    function cancel() {
      latest += 1;
      if (timer !== null) clearTimer(timer);
      timer = null;
    }

    function request(address) {
      cancel();
      const asked = latest;
      timer = setTimer(async () => {
        timer = null;
        let answer;
        try {
          answer = await probe(address);
        } catch (e) {
          answer = { answer: 'unreachable', detail: String(e) };
        }
        if (asked === latest) show(address, answer);
      }, delay);
    }

    return { request, cancel };
  }

  root.createRepositoryLookup = createRepositoryLookup;
})(globalThis);
