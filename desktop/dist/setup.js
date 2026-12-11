// The first-run wizard (REQ-017 AC5, ADR-0054). The app's commands do the work: setup_state (git and
// `setup check`), save_settings (`setup save`), store_secret (`secrets set`, value on standard input)
// and finish_setup (restart the backend with the new settings). Text from the backend is set as text,
// never as HTML.
'use strict';

const invoke = (command, args) => window.__TAURI__.core.invoke(command, args);
const $ = (id) => document.getElementById(id);
const steps = ['step-git', 'step-mode', 'step-systems', 'step-tokens', 'step-check'];
const fields = ['jiraBaseUrl', 'jiraProjectKey', 'issueRepositoryOwner', 'issueRepositoryName', 'bitbucketBaseUrl', 'gitHubGitUrl', 'repositoryOwner', 'repositoryName', 'teamCityBaseUrl'];
// The GitHub API URL is one setting, shown in each section that uses GitHub.
const githubApi = () => [...document.querySelectorAll('input.github-api')];
let report = null;

function show(id) {
  for (const step of steps) $(step).hidden = step !== id;
  $('step-count').textContent = `Step ${steps.indexOf(id) + 1} of ${steps.length}`;
  problem('');
  if (id === 'step-tokens') renderTokens();
  if (id === 'step-check') renderCheck();
}

function problem(text) {
  $('problem').textContent = text;
  $('problem').hidden = !text;
}

async function busy(button, work) {
  button.disabled = true;
  try {
    await work();
  } catch (e) {
    problem(String(e));
  } finally {
    button.disabled = false;
  }
}

const radios = (name) => [...document.getElementsByName(name)];
const radio = (name) => radios(name).find((r) => r.checked)?.value ?? null;
// Compared, not put into a selector: the value comes from settings.json, which a person may have edited.
function check(name, value) {
  const input = radios(name).find((r) => r.value === value);
  if (input) input.checked = true;
}

// Git (step 1) -----------------------------------------------------------------------------------

async function loadState() {
  const state = await invoke('setup_state');
  report = state.report;
  $('git-status').textContent = state.git ? `Found ${state.git}.` : 'Git was not found. The factory needs it to work on your repository.';
  $('git-status').className = state.git ? '' : 'detail bad';
  $('git-help').hidden = !!state.git;
  $('git-next').disabled = !state.git;
  fill(report.settings);
}

// Systems (step 3) -------------------------------------------------------------------------------

function fill(settings) {
  for (const field of fields) $(field).value = settings[field] ?? '';
  check('mode', settings.mode === 'Production' || report.mode === 'Production' ? 'Production' : 'Demo');
  check('issueTracker', settings.issueTracker ?? 'Jira');
  check('sourceControl', settings.sourceControl ?? 'Bitbucket');
  check('buildServer', settings.buildServer ?? 'TeamCity');
  check('executor', settings.executor ?? 'copilot-sdk');
  for (const input of githubApi()) input.value = settings.gitHubBaseUrl || 'https://api.github.com';
  showSystemFields();
}

function showSystemFields() {
  const issues = radio('issueTracker') === 'GitHubIssues';
  const github = radio('sourceControl') === 'GitHub';
  const actions = radio('buildServer') === 'GitHubActions';
  $('jira-fields').hidden = issues;
  $('issues-fields').hidden = !issues;
  $('bitbucket-fields').hidden = github;
  $('github-source-fields').hidden = !github;
  $('teamcity-fields').hidden = actions;
  $('actions-fields').hidden = !actions;
  $('repositoryOwnerLabel').textContent = github ? 'Repository owner (user or organisation)' : 'Bitbucket project key';
}

function systems() {
  const settings = Object.fromEntries(fields.map((f) => [f, $(f).value.trim()]));
  settings.gitHubBaseUrl = githubApi()[0].value.trim();
  settings.issueTracker = radio('issueTracker');
  settings.sourceControl = radio('sourceControl');
  settings.buildServer = radio('buildServer');
  settings.executor = radio('executor');
  return settings;
}

// Tokens (step 4) --------------------------------------------------------------------------------

function renderTokens() {
  const list = $('tokens');
  list.replaceChildren();
  for (const secret of report.secrets) {
    const item = document.createElement('li');
    const name = document.createElement('span');
    const code = document.createElement('code');
    code.textContent = secret.name;
    name.append(code, ` for ${secret.for}`);
    const state = document.createElement('span');
    state.className = `state ${secret.stored ? 'done' : secret.required ? 'missing' : ''}`;
    state.textContent = secret.stored ? 'Stored' : secret.required ? 'Needed' : 'Optional';
    const entry = document.createElement('form');
    entry.className = 'token-entry';
    const input = document.createElement('input');
    input.type = 'password';
    input.autocomplete = 'off';
    input.setAttribute('aria-label', `Token ${secret.name}`);
    input.placeholder = secret.stored ? 'Stored; type a new one to replace it' : 'Paste the token';
    const button = document.createElement('button');
    button.type = 'submit';
    button.textContent = secret.stored ? 'Replace' : 'Store';
    entry.append(input, button);
    entry.addEventListener('submit', (event) => {
      event.preventDefault();
      busy(button, async () => {
        const value = input.value;
        input.value = '';
        report = await invoke('store_secret', { name: secret.name, value });
        renderTokens();
      });
    });
    item.append(name, state, entry);
    list.append(item);
  }
}

// Check (step 5) ---------------------------------------------------------------------------------

function renderCheck() {
  const list = $('checks');
  list.replaceChildren();
  const rows = report.items.map((i) => ({ name: i.name, done: i.done, detail: i.done ? '' : `Missing: ${i.missing.join(', ')}` }));
  if (report.hosting.length > 0) rows.push({ name: 'This backend', done: false, detail: report.hosting.join('\n') });
  if (report.overridden.includes('Factory:Mode')) {
    rows.push({ name: 'Mode', done: false, detail: 'An environment variable or argument sets Factory:Mode; remove it so the wizard can choose the mode.' });
  }
  for (const row of rows) {
    const item = document.createElement('li');
    const name = document.createElement('span');
    name.textContent = row.name;
    const state = document.createElement('span');
    state.className = `state ${row.done ? 'done' : 'missing'}`;
    state.textContent = row.done ? 'Done' : 'Missing';
    const detail = document.createElement('span');
    detail.className = row.done ? 'detail' : 'detail bad';
    detail.textContent = row.detail;
    item.append(name, state);
    if (row.detail) item.append(detail);
    list.append(item);
  }
  const missing = rows.filter((r) => !r.done).length;
  $('check-summary').textContent = report.ready
    ? 'Everything real mode needs is set. Starting restarts the backend; it syncs the tickets from Jira as it starts.'
    : missing === 1
      ? 'Real mode still needs one thing. Without it the backend would refuse to start.'
      : `Real mode still needs ${missing} things. Without them the backend would refuse to start.`;
  $('overridden').hidden = report.overridden.length === 0;
  $('overridden').textContent = report.overridden.length === 0 ? ''
    : `An environment variable or argument sets ${report.overridden.join(', ')}, and wins over this wizard. Remove it, or the setting here does not take effect.`;
  $('where').textContent = `Settings are in ${report.settingsFile}; the tokens are encrypted in the secrets folder next to it.`;
  $('start-real').disabled = !report.ready;
}

// Wiring -----------------------------------------------------------------------------------------

for (const back of document.querySelectorAll('[data-back]')) back.addEventListener('click', () => show(back.dataset.back));
for (const name of ['issueTracker', 'sourceControl', 'buildServer']) for (const input of radios(name)) input.addEventListener('change', showSystemFields);
for (const input of githubApi()) input.addEventListener('input', () => { for (const other of githubApi()) if (other !== input) other.value = input.value; });

$('git-again').addEventListener('click', (e) => busy(e.currentTarget, loadState));
$('git-next').addEventListener('click', () => show('step-mode'));
$('mode-next').addEventListener('click', () => {
  if (radio('mode') === 'Production') show('step-systems');
  else finish($('mode-next'), 'Demo');
});
$('systems-next').addEventListener('click', (e) =>
  busy(e.currentTarget, async () => {
    // The mode stays as it is until "Start in real mode", so a wizard left half-way changes nothing.
    report = await invoke('save_settings', { settings: systems() });
    show('step-tokens');
  }));
$('tokens-next').addEventListener('click', (e) =>
  busy(e.currentTarget, async () => {
    report = (await invoke('setup_state')).report;
    show('step-check');
  }));
$('start-real').addEventListener('click', (e) => finish(e.currentTarget, 'Production'));
$('start-demo').addEventListener('click', (e) => finish(e.currentTarget, 'Demo'));

// The app stops the backend first and saves the mode only once it has stopped (finish_setup).
function finish(button, mode) {
  return busy(button, async () => {
    $('step-count').textContent = mode === 'Production' ? 'Starting the factory in real mode…' : 'Starting the factory in demo mode…';
    await invoke('finish_setup', { mode });
  });
}

show('step-git');
busy($('git-again'), loadState);
