// The first-run wizard (REQ-017 AC5, ADR-0054, ADR-0056). The app's commands do the work: setup_state
// (git, the agents on this machine and `setup check`), save_settings (`setup save`, then `secrets set`
// for the Jira and TeamCity tokens typed beside their addresses), probe_repository (`setup reach`,
// ADR-nqp9), store_secret (`secrets set`, value on standard input) and finish_setup
// (restart the backend with the new settings). The backend turns the repository address into systems
// and addresses and finds the Copilot and Claude command-line tools; this page only asks. Text from
// the backend is set as text, never as HTML.
'use strict';

const invoke = (command, args) => window.__TAURI__.core.invoke(command, args);
const $ = (id) => document.getElementById(id);
const steps = ['step-repo', 'step-agent', 'step-start'];
// The agent choices: the Copilot CLI, the Claude CLI with its login, or Claude with an API key.
const COPILOT = 'copilot-sdk';
const CLAUDE_CLI = 'claude-cli';
const CLAUDE_KEY = 'claude-key';
let report = null;
let hasGit = false;
// The address check shows its cross only once the person has left the field or pressed Continue,
// not while they are still typing the first characters.
let repoTouched = false;

function show(id) {
  for (const step of steps) $(step).hidden = step !== id;
  $('step-count').textContent = `Step ${steps.indexOf(id) + 1} of ${steps.length}`;
  problem('');
  if (id === 'step-agent') renderAgents();
  if (id === 'step-start') renderStart();
}

function problem(text) {
  $('problem').textContent = text;
  $('problem').hidden = !text;
}

// Runs `work` with `button` disabled. The backend's commands can take seconds (each starts the
// backend executable), so a `waiting` text tells the person what is going on meanwhile.
async function busy(button, work, waiting) {
  const label = button.textContent;
  button.disabled = true;
  if (waiting) button.textContent = waiting;
  try {
    await work();
  } catch (e) {
    problem(String(e));
  } finally {
    button.disabled = false;
    button.textContent = label;
    if (button === $('repo-next')) checkRepository();
  }
}

const radios = (name) => [...document.getElementsByName(name)];
const radio = (name) => radios(name).find((r) => r.checked)?.value ?? null;
const tool = (executor) => (report.agents ?? []).find((a) => a.executor === executor);
const sourceControl = () => report.settings.sourceControl ?? 'Bitbucket';

// Repository (step 1) ----------------------------------------------------------------------------

async function loadState() {
  $('git-status').hidden = false;
  $('git-status').textContent = 'Looking for git and the agents on this machine…';
  const state = await invoke('setup_state');
  report = state.report;
  $('git-status').hidden = !!state.git;
  $('git-status').textContent = state.git ? '' : 'Git was not found. The factory needs it to work on your repository: install git (on Windows from git-scm.com, on Ubuntu with sudo apt install git), then check again.';
  $('git-again').hidden = !!state.git;
  hasGit = !!state.git;
  if (!$('repositoryUrl').value) {
    $('repositoryUrl').value = report.settings.repositoryUrl ?? '';
    repoTouched = !!$('repositoryUrl').value;
  }
  checkRepository();
}

// The address is required: Continue waits for one that the backend will accept (parseRepositoryUrl
// reads it as RepositoryUrl.TryParse does; `setup save` checks it again). A well-formed address is
// then looked up with git (`setup reach`, ADR-nqp9): the check mark means a repository answered.
// A cross for "not found, or private" still lets the person go on, as a private repository answers
// only with the token stored in the last step.
let lookedUp = { address: null, answer: null };
const lookup = createRepositoryLookup(
  (address) => invoke('probe_repository', { url: address }),
  (address, answer) => {
    if (lookedUp.address !== address) return;
    lookedUp = { address, answer };
    checkRepository();
  });

function systemName(result) {
  if (result.system !== 'GitHub') return `Bitbucket Data Center ${result.server}`;
  return result.server === 'https://github.com' ? 'GitHub' : `GitHub Enterprise Server ${result.server}`;
}

// What the field shows: 'ok' with a check mark, 'bad' with a cross, or 'plain' with no mark.
function repositoryVerdict(result, showBad) {
  if (!result.ok) return { state: showBad ? 'bad' : 'plain', mark: showBad, text: showBad ? result.problem : '' };
  const named = `${systemName(result)}: ${result.owner}/${result.name}`;
  const answer = lookedUp.answer;
  if (!answer) return { state: 'plain', mark: false, text: `${named}. Looking for it…` };
  switch (answer.answer) {
    case 'found':
      return { state: 'ok', mark: true, text: named };
    case 'missing':
      return { state: 'bad', mark: true, text: `${named} was not found. Check the address for a typo. If the repository is private, continue: the factory reaches it with the token you store in the last step.` };
    case 'invalid':
      return { state: 'bad', mark: true, text: answer.detail };
    default:
      return { state: 'plain', mark: false, text: `${named}. It could not be looked up: ${answer.detail}` };
  }
}

function checkRepository() {
  const input = $('repositoryUrl');
  const result = parseRepositoryUrl(input.value);
  const address = input.value.trim();
  if (!result.ok) {
    lookup.cancel();
    lookedUp = { address: null, answer: null };
  } else if (lookedUp.address !== address) {
    lookedUp = { address, answer: null };
    lookup.request(address);
  }
  const verdict = repositoryVerdict(result, !result.ok && repoTouched && address !== '');
  const mark = $('repo-mark');
  mark.hidden = !verdict.mark;
  mark.className = verdict.state === 'ok' ? 'mark ok' : 'mark bad';
  mark.textContent = verdict.state === 'ok' ? '✓' : '✕';
  input.classList.toggle('valid', verdict.state === 'ok');
  input.classList.toggle('invalid', verdict.state === 'bad');
  input.setAttribute('aria-invalid', String(verdict.state === 'bad'));
  $('repo-verdict').className = verdict.state === 'plain' ? 'verdict' : `verdict ${verdict.state}`;
  $('repo-verdict').textContent = verdict.text;
  $('repo-next').disabled = !hasGit || !result.ok;
  return result.ok;
}

// Agent and systems (step 2) ---------------------------------------------------------------------

function agentChoices() {
  const copilot = tool(COPILOT);
  const claude = tool('claude');
  const found = (t) => (t?.version ? `Found ${t.version}` : 'Found');
  return [
    {
      value: COPILOT,
      name: 'GitHub Copilot',
      how: 'Copilot CLI, with its sign-in',
      status: copilot?.found ? `${found(copilot)}. It works as the account the Copilot CLI is signed in with.` : 'Not found. Install the Copilot CLI and sign in, then look again.',
      state: copilot?.found ? 'ok' : 'bad',
    },
    {
      value: CLAUDE_CLI,
      name: 'Claude',
      how: 'Claude Code CLI, with its login',
      status: !claude?.found ? 'Not found. Install Claude Code and run claude auth login, then look again.'
        : claude.signedIn === false ? `${found(claude)}, but not signed in. Run claude auth login, then look again.`
          : `${found(claude)}, signed in. It works as that account.`,
      state: !claude?.found || claude.signedIn === false ? 'bad' : 'ok',
    },
    {
      value: CLAUDE_KEY,
      name: 'Claude',
      how: 'Anthropic API key, no CLI needed',
      status: 'You store the key in the next step.',
      state: 'plain',
    },
  ];
}

function savedChoice() {
  const s = report.settings;
  if (s.executor === 'claude') return s.claudeRuntime === 'Cli' ? CLAUDE_CLI : CLAUDE_KEY;
  if (s.executor === COPILOT) return COPILOT;
  return null;
}

function renderAgents() {
  const github = sourceControl() === 'GitHub';
  $('repo-summary').textContent = report.settings.repositoryUrl
    ? `${github ? 'GitHub' : 'Bitbucket'}: ${report.settings.repositoryUrl}`
    : '';
  const choices = agentChoices();
  const chosen = radio('agent') ?? savedChoice() ?? choices.find((c) => c.state === 'ok')?.value ?? COPILOT;
  const list = $('agents');
  list.replaceChildren();
  for (const choice of choices) {
    const label = document.createElement('label');
    const input = document.createElement('input');
    input.type = 'radio';
    input.name = 'agent';
    input.value = choice.value;
    input.checked = choice.value === chosen;
    const head = document.createElement('span');
    head.className = 'agent-head';
    const name = document.createElement('strong');
    name.textContent = choice.name;
    const how = document.createElement('span');
    how.className = 'how';
    how.textContent = choice.how;
    head.append(name, how);
    const status = document.createElement('span');
    status.className = `agent-status ${choice.state}`;
    if (choice.state !== 'plain') {
      const mark = document.createElement('span');
      mark.className = `mark ${choice.state}`;
      mark.setAttribute('aria-hidden', 'true');
      mark.textContent = choice.state === 'ok' ? '✓' : '✕';
      status.append(mark);
    }
    const words = document.createElement('span');
    words.textContent = choice.status;
    status.append(words);
    label.append(input, head, status);
    list.append(label);
  }
  const s = report.settings;
  $('jiraBaseUrl').value = s.jiraBaseUrl ?? '';
  $('jiraProjectKey').value = s.jiraProjectKey ?? '';
  $('teamCityBaseUrl').value = s.teamCityBaseUrl ?? '';
  $('useJira').checked = github && s.issueTracker === 'Jira';
  $('useTeamCity').checked = github && s.buildServer === 'TeamCity';
  $('other-systems').hidden = !github;
  $('other-systems').open = $('useJira').checked || $('useTeamCity').checked;
  for (const [id, system] of SYSTEM_TOKENS) showTokenState(id, system);
  showSystemFields();
}

// The tokens asked for beside the systems' addresses (AC5.3): field id and the system the check
// names it for. A typed value is kept until it is saved; the field never shows a stored one.
const SYSTEM_TOKENS = [['jiraToken', 'Jira'], ['teamCityToken', 'TeamCity']];

function showTokenState(id, system) {
  const stored = !!report.secrets.find((s) => s.for === system)?.stored;
  const state = $(`${id}-state`);
  state.className = stored ? 'state done' : 'state';
  state.textContent = stored ? 'Stored' : '';
  $(id).placeholder = stored ? 'Stored; type a new one to replace it' : 'Paste the token';
}

function systemTokens() {
  const w = wanted();
  const tokens = {};
  if (w.jira) tokens.Jira = $('jiraToken').value;
  if (w.teamCity) tokens.TeamCity = $('teamCityToken').value;
  return tokens;
}

// Bitbucket's tickets and builds are Jira and TeamCity; with GitHub they are asked for only when chosen.
function wanted() {
  const github = sourceControl() === 'GitHub';
  return { jira: !github || $('useJira').checked, teamCity: !github || $('useTeamCity').checked, github };
}

function showSystemFields() {
  const w = wanted();
  $('system-fields').hidden = !w.jira && !w.teamCity;
  $('jira-fields').hidden = !w.jira;
  $('teamcity-fields').hidden = !w.teamCity;
}

function agentSettings() {
  switch (radio('agent')) {
    case CLAUDE_CLI: return { executor: 'claude', claudeRuntime: 'Cli', claudeCliPath: tool('claude')?.path ?? '' };
    case CLAUDE_KEY: return { executor: 'claude', claudeRuntime: 'ApiKey', claudeCliPath: '' };
    default: return { executor: COPILOT, copilotCliPath: tool(COPILOT)?.path ?? '' };
  }
}

function systemSettings() {
  const w = wanted();
  const settings = {
    issueTracker: w.jira ? 'Jira' : 'GitHubIssues',
    buildServer: w.teamCity ? 'TeamCity' : 'GitHubActions',
  };
  if (w.jira) {
    settings.jiraBaseUrl = $('jiraBaseUrl').value.trim();
    settings.jiraProjectKey = $('jiraProjectKey').value.trim();
  }
  if (w.teamCity) settings.teamCityBaseUrl = $('teamCityBaseUrl').value.trim();
  return settings;
}

// Tokens and check (step 3) ----------------------------------------------------------------------

function renderStart() {
  renderTokens();
  renderCheck();
}

// The GitHub token is a fallback: the factory asks `gh auth token` first (ADR-0056), so it is offered
// folded away unless it is required or already stored.
const GITHUB_TOKEN = 'github-token';

function renderTokens() {
  const list = $('tokens');
  list.replaceChildren();
  // The Copilot token is optional (the CLI's login is used): it is shown only when one is stored.
  const shown = report.secrets.filter((s) => s.required || s.stored || s.name === GITHUB_TOKEN);
  for (const secret of shown) {
    const item = document.createElement('li');
    const name = document.createElement('span');
    const code = document.createElement('code');
    code.textContent = secret.name;
    name.append(code, ` for ${secret.for}`);
    const state = document.createElement('span');
    state.className = `state ${secret.stored ? 'done' : secret.required ? 'missing' : ''}`;
    state.textContent = secret.stored ? 'Stored' : secret.required ? 'Needed' : 'Optional';
    const entry = tokenEntry(secret);
    if (secret.name === GITHUB_TOKEN && !secret.required && !secret.stored) {
      const fallback = document.createElement('details');
      fallback.className = 'fallback';
      const summary = document.createElement('summary');
      summary.textContent = 'No GitHub CLI on this machine? Store a token instead';
      const why = document.createElement('p');
      why.className = 'detail';
      why.textContent = 'The factory reads and comments on issues, pushes branches and opens pull requests itself, '
        + 'and starts GitHub Actions; it needs a GitHub token for that. It takes the one of the GitHub CLI '
        + '(gh auth login), so with gh signed in there is nothing to do here.';
      fallback.append(summary, why, entry);
      item.append(name, state, fallback);
    } else {
      item.append(name, state, entry);
    }
    list.append(item);
  }
  const needed = shown.some((s) => s.required || s.name !== GITHUB_TOKEN);
  $('tokens-intro').textContent = (needed
    ? 'Store the tokens of the systems below. '
    : 'Nothing to store if the GitHub CLI is signed in on this machine. ')
    + 'Each token is encrypted for your user account here, never shown again and never written to a settings file. '
    + 'The agents never get these tokens; the factory pushes, comments and opens pull requests itself.';
}

function tokenEntry(secret) {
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
    if (!input.value.trim()) {
      input.focus();
      return;
    }
    // The value stays in the field until it is stored, so a failed store can be tried again as it is.
    input.readOnly = true;
    busy(button, async () => {
      try {
        report = await invoke('store_secret', { name: secret.name, value: input.value });
      } finally {
        input.readOnly = false;
      }
      renderStart();
    }, 'Storing…');
  });
  return entry;
}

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
    ? 'Everything real mode needs is set. Starting restarts the backend; it syncs the tickets as it starts.'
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
for (const id of ['useJira', 'useTeamCity']) $(id).addEventListener('change', showSystemFields);

$('git-again').addEventListener('click', (e) => busy(e.currentTarget, loadState, 'Checking…'));
$('repositoryUrl').addEventListener('input', checkRepository);
$('repositoryUrl').addEventListener('blur', () => {
  repoTouched = true;
  checkRepository();
});
$('repositoryUrl').addEventListener('keydown', (e) => {
  if (e.key !== 'Enter') return;
  repoTouched = true;
  if (checkRepository()) $('repo-next').click();
});
$('repo-next').addEventListener('click', (e) =>
  busy(e.currentTarget, async () => {
    if (!checkRepository()) return;
    // The mode stays as it is until "Start in real mode", so a wizard left half-way changes nothing.
    // The agents were looked for when the wizard opened; looking again here only made Continue slow.
    const agents = report.agents;
    report = await invoke('save_settings', { settings: { repositoryUrl: $('repositoryUrl').value.trim() }, agents: false });
    report.agents = agents;
    show('step-agent');
  }, 'Saving…'));
$('agents-again').addEventListener('click', (e) =>
  busy(e.currentTarget, async () => {
    report = (await invoke('setup_state')).report;
    renderAgents();
  }, 'Looking…'));
$('agent-next').addEventListener('click', (e) =>
  busy(e.currentTarget, async () => {
    report = await invoke('save_settings', { settings: { ...agentSettings(), ...systemSettings() }, tokens: systemTokens() });
    for (const [id] of SYSTEM_TOKENS) $(id).value = '';
    show('step-start');
  }, 'Saving…'));
$('start-real').addEventListener('click', (e) => finish(e.currentTarget, 'Production'));
$('start-demo').addEventListener('click', (e) => finish(e.currentTarget, 'Demo'));
$('start-demo-first').addEventListener('click', (e) => finish(e.currentTarget, 'Demo'));

// The app stops the backend first and saves the mode only once it has stopped (finish_setup).
function finish(button, mode) {
  return busy(button, async () => {
    $('step-count').textContent = mode === 'Production' ? 'Starting the factory in real mode…' : 'Starting the factory in demo mode…';
    await invoke('finish_setup', { mode });
  });
}

show('step-repo');
busy($('git-again'), loadState, 'Checking…');
