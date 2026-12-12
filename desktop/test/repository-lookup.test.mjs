// REQ-017 AC5.2, ADR-nqp9: the wizard asks git once typing stops and shows only the answer for the
// address as it is now. Run with `npm test`.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import '../dist/repository-lookup.js';

// Timers the test runs by hand, so nothing waits.
function manualTimers() {
  const pending = new Map();
  let next = 0;
  return {
    setTimer: (run) => { next += 1; pending.set(next, run); return next; },
    clearTimer: (id) => pending.delete(id),
    async runAll() {
      const runs = [...pending.values()];
      pending.clear();
      for (const run of runs) await run();
    },
    get count() { return pending.size; },
  };
}

test('createRepositoryLookup_WhenTypingGoesOn_ShouldAskOnlyForTheLastAddress', async () => {
  const timers = manualTimers();
  const asked = [];
  const shown = [];
  const lookup = createRepositoryLookup(async (a) => { asked.push(a); return { answer: 'found' }; }, (a, r) => shown.push([a, r.answer]), timers);

  lookup.request('https://github.com/kuenstl/thermostat-dem');
  lookup.request('https://github.com/kuenstl/thermostat-demo');
  assert.equal(timers.count, 1);
  await timers.runAll();

  assert.deepEqual(asked, ['https://github.com/kuenstl/thermostat-demo']);
  assert.deepEqual(shown, [['https://github.com/kuenstl/thermostat-demo', 'found']]);
});

test('createRepositoryLookup_WhenTheAddressChangesWhileGitIsAsked_ShouldDropTheEarlierAnswer', async () => {
  const timers = manualTimers();
  const shown = [];
  let answerEarlier;
  const lookup = createRepositoryLookup(
    (a) => (a.endsWith('-demo') ? new Promise((resolve) => { answerEarlier = resolve; }) : Promise.resolve({ answer: 'missing' })),
    (a, r) => shown.push([a, r.answer]),
    timers);

  lookup.request('https://github.com/kuenstl/thermostat-demo');
  const earlier = timers.runAll();
  lookup.request('https://github.com/kuenstl/thermostat-dem');
  await timers.runAll();
  answerEarlier({ answer: 'found' });
  await earlier;

  assert.deepEqual(shown, [['https://github.com/kuenstl/thermostat-dem', 'missing']]);
});

test('createRepositoryLookup_WhenCancelled_ShouldShowNothing', async () => {
  const timers = manualTimers();
  const shown = [];
  const lookup = createRepositoryLookup(async () => ({ answer: 'found' }), (a) => shown.push(a), timers);

  lookup.request('https://github.com/kuenstl/software-factory');
  lookup.cancel();
  await timers.runAll();

  assert.deepEqual(shown, []);
});

test('createRepositoryLookup_WhenTheCommandFails_ShouldShowItAsUnreachable', async () => {
  const timers = manualTimers();
  const shown = [];
  const lookup = createRepositoryLookup(async () => { throw new Error('the backend could not be started'); }, (a, r) => shown.push(r), timers);

  lookup.request('https://github.com/kuenstl/software-factory');
  await timers.runAll();

  assert.equal(shown[0].answer, 'unreachable');
  assert.match(shown[0].detail, /could not be started/);
});
