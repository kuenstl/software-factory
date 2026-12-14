// Looks into the installed app's windows through WebView2's DevTools port (REQ-017 AC1, AC2):
// the first-run wizard is finished with "Demo", then the factory's window must show the UI, not a
// white page. smoke-windows.ps1 starts the app with WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS set to
// --remote-debugging-port=<port> and runs this script.
// Usage: node scripts/window-check.mjs <port> <screenshot.png>
import { writeFileSync } from 'node:fs';

const port = Number(process.argv[2] ?? 9222);
const screenshot = process.argv[3] ?? 'window.png';
const pause = (ms) => new Promise((done) => setTimeout(done, ms));

async function targets() {
  try {
    const response = await fetch(`http://127.0.0.1:${port}/json/list`);
    return (await response.json()).filter((t) => t.type === 'page');
  } catch {
    return [];
  }
}

/** One DevTools session on a page: `send` a command, `events` collected. */
function session(target) {
  const socket = new WebSocket(target.webSocketDebuggerUrl);
  const pending = new Map();
  const events = [];
  let next = 0;
  socket.onmessage = ({ data }) => {
    const message = JSON.parse(data);
    if (typeof message.id === 'number') {
      const done = pending.get(message.id);
      pending.delete(message.id);
      if (typeof done === 'function') done(message);
    } else {
      events.push(message);
    }
  };
  const opened = new Promise((done, fail) => {
    socket.onopen = done;
    socket.onerror = fail;
  });
  const send = async (method, params = {}) => {
    await opened;
    const id = ++next;
    const answer = new Promise((done, fail) => {
      pending.set(id, done);
      setTimeout(() => fail(new Error(`${method} got no answer`)), 15_000);
    });
    socket.send(JSON.stringify({ id, method, params }));
    return answer;
  };
  return { send, events, close: () => socket.close() };
}

async function evaluate(page, expression) {
  const answer = await page.send('Runtime.evaluate', { expression, awaitPromise: true, returnByValue: true });
  return answer.result?.result?.value ?? answer.result?.exceptionDetails ?? answer.error;
}

async function waitFor(what, find) {
  const deadline = Date.now() + 120_000;
  while (Date.now() < deadline) {
    const found = await find();
    if (found) return found;
    await pause(1000);
  }
  console.log('Targets:', JSON.stringify(await targets(), null, 2));
  throw new Error(`Timed out waiting for ${what}.`);
}

// 1. The first-run wizard: finish it with "Demo", as a person would.
const wizard = await waitFor('the first-run wizard', async () => (await targets()).find((t) => t.url.endsWith('/setup.html')));
console.log('Wizard: %s', wizard.url);
const setup = session(wizard);
await waitFor('the wizard to load', async () => (await evaluate(setup, 'document.readyState')) === 'complete');
console.log('finish_setup:', JSON.stringify(await evaluate(setup, "window.__TAURI_INTERNALS__.invoke('finish_setup', { mode: 'Demo' }).then(() => 'ok', (e) => 'refused: ' + e)")));
setup.close();

// 2. The factory's window: the start page, then the UI of the local backend.
let ui;
try {
  ui = await waitFor('the factory window on the local backend', async () => (await targets()).find((t) => /^http:\/\/127\.0\.0\.1:\d+\//.test(t.url)));
} catch (problem) {
  // Show what the other windows hold, then fail.
  for (const target of await targets()) {
    const other = session(target);
    console.log('%s %s', target.url, JSON.stringify(await evaluate(other, 'document.documentElement.outerHTML.slice(0, 1500)').catch((e) => e.message)));
    other.close();
  }
  throw problem;
}
console.log('Factory window: %s', ui.url);
const page = session(ui);
await page.send('Runtime.enable');
await page.send('Log.enable');
let text = '';
try {
  text = await waitFor('the UI to show "Needs you"', async () => {
    const shown = await evaluate(page, 'document.body ? document.body.innerText : ""');
    return typeof shown === 'string' && shown.includes('Needs you') ? shown : null;
  });
} finally {
  const shot = await page.send('Page.captureScreenshot', { format: 'png' }).catch((e) => ({ error: e.message }));
  if (shot.result?.data) writeFileSync(screenshot, Buffer.from(shot.result.data, 'base64'));
  console.log('Page:', JSON.stringify(await evaluate(page, '({ url: location.href, ready: document.readyState, html: document.documentElement.outerHTML.slice(0, 1500) })'), null, 2));
  for (const event of page.events) {
    if (event.method === 'Runtime.exceptionThrown' || event.method === 'Log.entryAdded' || event.method === 'Runtime.consoleAPICalled') {
      console.log('%s %s', event.method, JSON.stringify(event.params).slice(0, 800));
    }
  }
  page.close();
}
console.log('The factory window shows the UI:\n%s', text.slice(0, 300));
