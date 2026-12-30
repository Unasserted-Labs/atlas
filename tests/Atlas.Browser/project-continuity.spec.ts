import { execFileSync } from 'node:child_process';
import { expect } from '@playwright/test';
import { test, initialize } from './folder';
import { mkdirSync, mkdtempSync, readdirSync, readFileSync, rmSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { basename, join } from 'node:path';

test('Codex setup preserves existing settings, supports reapplying and removes only the ATLAS entries', async ({page, request}) => {
  const cwd = mkdtempSync(join(tmpdir(), 'atlas project '));
  const config = join(cwd, '.codex', 'config.toml');
  const original = '# Existing settings\n[mcp_servers.notes]\ncommand = "notes"\n';
  mkdirSync(join(cwd, '.codex'));
  writeFileSync(config, original);
  const button = (name: string) => page.getByRole('button', {name, exact: true});
  let url: string | undefined;
  try {
    await initialize(page, cwd);
    await page.getByRole('button', {name:'Agent tools'}).click();
    await expect(page.getByRole('checkbox', {name:'Set up Codex Desktop'})).not.toBeChecked();
    await page.getByRole('checkbox', {name:'Set up Codex Desktop'}).check();
    const created = page.waitForResponse(r => r.url().endsWith('/api/projects') && r.request().method() === 'POST');
    await button('Connect project').click();
    const {project, token} = await (await created).json();
    url = '/api/projects/' + project.id;
    const installed = page.getByRole('heading', {name:'MCP and hooks installed'});
    await expect(installed).toBeVisible();
    await expect(page.getByLabel('ATLAS_PROJECT_TOKEN')).toHaveCount(0);
    await expect(button('Copy test prompt')).toBeVisible();
    const contents = readFileSync(config, 'utf8');
    expect(contents).toContain(original);
    expect(contents).toContain('[mcp_servers.atlas_project]');
    expect(contents).toContain('[[hooks.SessionStart]]');
    expect(contents).not.toContain(token);
    const reapplied = page.waitForResponse(r => r.url().endsWith('/codex/install'));
    await button('Reapply setup').click();
    expect((await reapplied).ok()).toBeTruthy();
    await expect(installed).toBeVisible();
    expect(readFileSync(config, 'utf8')).toBe(contents);
    await button('Remove ATLAS entries').click();
    await expect(button('Set up Codex Desktop')).toBeVisible();
    expect(readFileSync(config, 'utf8')).toBe(original);
    await button('Set up Codex Desktop').click();
    await expect(installed).toBeVisible();
    await button('Project settings').click();
    await button('Disconnect project').click();
    await button('Revoke access').click();
    await expect(button('Connect project')).toBeVisible();
    expect(readFileSync(config, 'utf8')).toBe(original);
    url = undefined;
  } finally {
    if (url) await request.post(url + '/delete', {data:{}});
    rmSync(cwd, {recursive:true, force:true});
  }
});

test('failed automatic setup keeps the project and allows a retry without registering twice', async ({page, request}) => {
  const cwd = mkdtempSync(join(tmpdir(), 'atlas-retry-'));
  const button = (name: string) => page.getByRole('button', {name, exact: true});
  let url: string | undefined;
  try {
    await page.route('**/api/projects/*/codex/install', route => route.fulfill({
      status:409, json:{detail:'Check permissions on .codex/config.toml.'}
    }), {times:1});
    await initialize(page, cwd);
    await page.getByRole('button', {name:'Agent tools'}).click();
    await page.getByRole('checkbox', {name:'Set up Codex Desktop'}).check();
    const created = page.waitForResponse(r => r.url().endsWith('/api/projects') && r.request().method() === 'POST');
    await button('Connect project').click();
    const {project} = await (await created).json();
    url = '/api/projects/' + project.id;
    await expect(page.getByRole('alert')).toContainText('Project added. Codex setup failed. Check permissions');
    await expect(page.getByRole('heading',{name:project.name})).toHaveCount(1);
    await expect(page.getByLabel('ATLAS_PROJECT_TOKEN')).toHaveCount(0);
    expect(readdirSync(cwd)).toEqual(expect.arrayContaining(['.atlas', '.git', 'AGENTS.md']));
    expect(readdirSync(cwd)).not.toContain('.codex');
    await button('Set up Codex Desktop').click();
    await expect(page.getByRole('heading', {name:'MCP and hooks installed'})).toBeVisible();
    await expect(page.getByRole('alert')).toHaveCount(0);
    await expect(page.getByRole('heading',{name:project.name})).toHaveCount(1);
  } finally {
    if (url) await request.post(url + '/delete', {data:{}});
    rmSync(cwd, {recursive:true, force:true});
  }
});

test('Codex diagnostics separate hints, fetched briefs and saved proposals while grants can be paused, rotated or deleted', async ({page, request}) => {
  const cwd = mkdtempSync(join(tmpdir(), 'atlas-checkout-'));
  const button = (name: string) => page.getByRole('button', {name, exact: true});
  let url: string | undefined;
  try {
    await initialize(page, cwd);
    await page.getByRole('button', {name:'Agent tools'}).click();
    await expect(page.getByLabel('Project name')).toHaveValue(basename(cwd));
    await page.getByLabel('Project name').fill('Inventory demo');
    await expect(page.getByRole('checkbox', {name:'Set up Codex Desktop'})).not.toBeChecked();
    await expect(page.getByRole('checkbox', {name: /Let connected agents save/})).not.toBeChecked();
    await page.getByRole('checkbox', {name: /Let connected agents save/}).check();
    const created = page.waitForResponse(r => r.url().endsWith('/api/projects') && r.request().method() === 'POST');
    await button('Connect project').click();
    const {agentUrl, project} = await (await created).json();
    url = '/api/projects/' + project.id;
    const token = await page.getByLabel('ATLAS_PROJECT_TOKEN').inputValue();
    expect(token).toMatch(/^atlas_project_/);
    await expect(page.locator('pre')).toContainText('--project-mcp');
    await expect(page.locator('pre')).toContainText('ATLAS_AGENT_URL');
    await expect(page.locator('pre')).not.toContainText('command = "Atlas"');
    await expect(page.locator('pre')).not.toContainText('--session');
    await expect(page.locator('pre')).not.toContainText(token);
    await button('I’ve saved the token').click();
    await expect(page.getByLabel('ATLAS_PROJECT_TOKEN')).toHaveCount(0);
    const headers = {Authorization: 'Bearer ' + token};
    const call = (path: string, data: object) => request.post(agentUrl + '/agent/v1/project/' + path, {headers, data});
    const event = await call('host', {client:'codex', cwd, sessionId: 'abc', eventId:'start', kind:'start'});
    expect(event.ok()).toBeTruthy();
    const {handle} = await event.json();
    const metric = (label: string) => page.getByRole('term').filter({hasText:label}).locator('..').getByRole('definition');
    await button('Reload').click();
    await expect(metric('Hint issued')).not.toHaveText('Not observed');
    await expect(metric('Brief requested')).toHaveText('Not observed');
    const brief = await call('context', {handle});
    expect(brief.ok()).toBeTruthy();
    await button('Reload').click();
    await expect(metric('Brief requested')).not.toHaveText('Not observed');
    await expect(metric('Proposal saved')).toHaveText('Not observed');
    const {head} = await brief.json();
    const result = await call('contribute', {handle, expectedHead: head, retryKey: 'trial',
      changes: [{specialist:'Rendering', kind:'procedure', text:'Compare the frame times.'}]});
    expect(result.ok()).toBeTruthy();
    await button('Reload').click();
    await expect(metric('Proposal saved')).not.toHaveText('Not observed');
    await button('Pause access').click();
    await expect(button('Resume access')).toBeVisible();
    expect((await call('context', {})).status()).toBe(401);
    await page.reload();
    await expect(page.getByRole('article')).toContainText('Compare the frame times.');
    await expect(page.getByRole('article')).toContainText('proposed');
    await button('Agent tools').click();
    await expect(page.getByRole('heading', {name:'Inventory demo'})).toBeVisible();
    await expect(button('Resume access')).toBeVisible();
    await expect(page.getByLabel('ATLAS_PROJECT_TOKEN')).toHaveCount(0);
    await page.getByRole('checkbox', {name:/Include/}).check();
    await expect(page.getByRole('article')).toContainText('Compare the frame times.');
    await expect(page.getByRole('article')).toContainText('proposed');
    await expect(button('Worktree')).toHaveCount(0);
    await expect(button('Fork')).toHaveCount(0);
    await expect(button('Checkpoints')).toHaveCount(0);
    await expect(button('Compare')).toHaveCount(0);
    await expect(page.getByLabel('Expertise branch')).toHaveCount(0);
    await button('Resume access').click();
    await expect(button('Pause access')).toBeVisible();
    await button('Codex Desktop').click();
    await page.getByText('Manual setup and project token').click();
    await button('Replace project token').click();
    await button('Replace token').click();
    await expect(page.getByLabel('ATLAS_PROJECT_TOKEN')).toBeVisible();
    expect(await page.getByLabel('ATLAS_PROJECT_TOKEN').inputValue()).not.toBe(token);
    expect((await call('context', {})).status()).toBe(401);
    await button('I’ve saved the token').click();
    await button('Project settings').click();
    await button('Disconnect project').click();
    await button('Cancel').click();
    await button('Disconnect project').click();
    await button('Revoke access').click();
    await expect(button('Connect project')).toBeVisible();
    expect(readdirSync(cwd)).toEqual(expect.arrayContaining(['.atlas', '.git', 'AGENTS.md']));
    expect(readdirSync(cwd)).not.toContain('.codex');
    url = undefined;
  } finally {
    if (url) await request.post(url + '/delete', {data: {}});
    rmSync(cwd, {recursive: true, force: true});
  }
});

test('tracked Codex settings stay untouched and connecting the project still succeeds', async ({page, request}) => {
  const cwd = mkdtempSync(join(tmpdir(), 'atlas-tracked-'));
  const config = join(cwd, '.codex', 'config.toml');
  let url: string | undefined;
  try {
    execFileSync('git', ['init', '-q'], {cwd});
    mkdirSync(join(cwd, '.codex'));
    writeFileSync(config, '# shared');
    execFileSync('git', ['add', '.codex/config.toml'], {cwd});
    await initialize(page, cwd);
    await page.getByRole('button', {name:'Agent tools'}).click();
    await page.getByRole('checkbox', {name:'Set up Codex Desktop'}).check();
    const created = page.waitForResponse(r => r.url().endsWith('/api/projects') && r.request().method() === 'POST');
    await page.getByRole('button', {name:'Connect project'}).click();
    const {project} = await (await created).json();
    url = '/api/projects/' + project.id;
    await expect(page.getByRole('heading', {name:'Git tracks this configuration'})).toBeVisible();
    await expect(page.getByRole('button', {name:'Set up Codex Desktop'})).toHaveCount(0);
    await expect(page.getByRole('alert')).toHaveCount(0);
    expect(readFileSync(config, 'utf8')).toBe('# shared');
    await page.getByRole('button', {name:'Explorer', exact:true}).click();
    await expect(page.getByRole('button', {name:'Add lesson'})).toBeVisible();
  } finally {
    if (url) await request.post(url + '/delete', {data:{}});
    rmSync(cwd, {recursive:true, force:true});
  }
});

test('revoke headless connections from the start screen and folder switcher without opening their stores', async ({page, request}) => {
  const root = mkdtempSync(join(tmpdir(), 'atlas-access-'));
  const missing = join(root, 'missing');
  const blank = join(root, 'blank');
  const active = join(root, 'active');
  const paths: string[] = [];
  const button = (name: string) => page.getByRole('button', {name, exact:true});
  async function register(name: string, root: string) {
    const result = await request.post('/api/projects', {data:{name, root}});
    expect(result.ok()).toBeTruthy();
    const {agentUrl, project, token} = await result.json();
    paths.push('/api/projects/' + project.id);
    return async () => (await request.post(agentUrl + '/agent/v1/project/context',
      {headers:{Authorization:'Bearer ' + token}, data:{}})).status();
  }
  try {
    for (const folder of [missing, blank, active]) mkdirSync(folder);
    const first = await register('Blank', blank);
    const second = await register('Missing', missing);
    await page.goto('/');
    await button('Manage agent access').click();
    await button('Disconnect Blank').click();
    await expect(page.getByRole('dialog')).toContainText(blank);
    await button('Cancel').click();
    expect(await first()).toBe(200);
    await button('Disconnect Blank').click();
    await button('Revoke access').click();
    await expect(button('Disconnect Missing')).toBeVisible();
    expect(await first()).toBe(401);
    expect(await second()).toBe(200);
    expect(readdirSync(blank)).toEqual([]);
    expect((await (await request.get('/api/folders')).json()).folders).toEqual([]);
    await button('Close dialog').click();
    await initialize(page, active);
    rmSync(missing, {recursive:true});
    await button('Switch folder').click();
    await button('Manage agent access').click();
    await button('Disconnect Missing').click();
    await button('Revoke access').click();
    await expect(page.getByRole('dialog')).toContainText('No agent connections');
    expect(await second()).toBe(401);
    expect(readdirSync(root)).not.toContain('missing');
    await button('Close dialog').click();
    await expect(button('Switch folder')).toHaveAttribute('title',active);
  } finally {
    for (const path of paths) await request.post(path + '/delete', {data:{}});
    rmSync(root, {recursive:true,force:true});
  }
});
