import { test, expect } from '@playwright/test';
import { execFileSync } from 'node:child_process';
import { mkdtempSync, rmSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';

test('project history, corrections, read-only pins and branches are usable with portable specialist links', async ({page, request}) => {
  const cwd = mkdtempSync(join(tmpdir(), 'atlas-project-'));
  const button = (name: string) => page.getByRole('button', {name, exact: true});
  const field = (name: string) => page.getByLabel(name, {exact: true});
  let url: string | undefined;
  const original = 'Increase importer speed by skipping boundary checks.';
  const revised = 'Skipping boundary checks loses stock records.';
  try {
    execFileSync('git', ['init', '--quiet', cwd]);
    execFileSync('git', ['-c', 'user.name=Fixture', '-c', 'user.email=fixture@example.org',
      'commit', '--quiet', '--allow-empty', '-m', 'Start'], {cwd});
    const created = await request.post('/api/projects', {data: {name: 'Importer', root: cwd}});
    expect(created.ok()).toBeTruthy();
    url = '/api/projects/' + (await created.json()).project.id;
    await page.goto('/');
    await button('Importer').click();
    await button('Add lesson').click();
    await field('Specialist').fill('Inventory');
    await page.getByRole('textbox', {name: 'Lesson', exact: true}).fill(original);
    await field('Checkpoint summary').fill('Initial experiment');
    await button('Save checkpoint').click();
    await expect(page.getByRole('dialog')).toHaveCount(0);
    await expect(page.getByText(original, {exact: true})).toBeVisible();
    await button('View evidence').click();
    await button('Correct lesson').click();
    await page.getByRole('textbox', {name: 'Lesson', exact: true}).fill(revised);
    await field('Evidence').fill('Stock count regression');
    await field('Applies when').fill('Paged import');
    await field('How to verify').fill('Run importer test 2');
    await field('Checkpoint summary').fill('Correct the importer decision');
    await button('Save checkpoint').click();
    await expect(page.getByRole('dialog')).toHaveCount(0);
    await expect(page.getByText(revised, {exact: true})).toBeVisible();
    await expect(page.getByText(original)).toHaveCount(0);
    await button('View evidence').click();
    await expect(page.getByText('Stock count regression')).toBeVisible();
    await expect(page.getByText('Paged import')).toBeVisible();
    await expect(page.getByText('Run importer test 2')).toBeVisible();
    await button('Previous lesson').click();
    await expect(page.getByRole('dialog')).toContainText(original);
    await button('Close dialog').click();
    await button('Timeline').click();
    await page.getByRole('article').filter({hasText: 'Initial experiment'}).getByText('Inspect checkpoint').click();
    await expect(page.getByText(original)).toBeVisible();
    await expect(page.getByText(revised)).toHaveCount(0);
    await button('Pin for Codex').click();
    await expect(button('Unpin and return to branch')).toBeVisible();
    await page.reload();
    await button('Importer').click();
    await expect(page.getByText(original)).toBeVisible();
    await expect(button('Add lesson')).toHaveCount(0);
    await button('Unpin and return to branch').click();
    await expect(page.getByText(revised)).toBeVisible();
    await expect(button('Worktree')).toBeVisible();
    await button('Fork').click();
    await field('Branch name').fill('trial');
    await button('Fork branch').click();
    await field('Expertise branch').selectOption('trial');
    await button('Switch branch').click();
    await expect(field('Expertise branch')).toHaveValue('trial');
    await button('Add lesson').click();
    await field('Specialist').fill('Verification');
    await field('Lesson').fill('Alternative pagination check.');
    await button('Save checkpoint').click();
    await expect(page.getByRole('dialog')).toHaveCount(0);
    await expect(page.getByRole('article').getByText('Alternative pagination check.')).toBeVisible();
    await field('Expertise branch').selectOption('main');
    await button('Switch branch').click();
    await expect(field('Expertise branch')).toHaveValue('main');
    await expect(page.getByText(revised)).toBeVisible();
    await expect(page.getByText('Alternative pagination check.')).toHaveCount(0);
    await button('Timeline').click();
    await page.getByRole('article').first().getByText('View changes').click();
    await expect(page.getByRole('dialog')).toContainText('Inventory');
    await button('Close dialog').click();
    await button('Explorer').click();
    await button('Link to specialist').click();
    await field('Target specialist').fill('Shipping');
    await button('Save link').click();
    await expect(page.getByRole('dialog')).toHaveCount(0);
    await page.getByRole('button', {name: /^Shipping/}).click();
    await expect(page.getByRole('article')).toContainText(revised);
    await button('Project settings').click();
    const repositoryPath = await field('Repository path').inputValue();
    expect(repositoryPath).toBeTruthy();
    await button('Add project').click();
    const other = mkdtempSync(join(tmpdir(), 'atlas-clone-'));
    try {
      await field('Project name').fill('Portable copy');
      await field('Project folder').fill(other);
      await page.getByText('Start from an existing expertise repository').click();
      await field('Local path to trusted expertise repository').fill(repositoryPath);
      await button('Connect project').click();
      await expect(page.getByRole('heading', {name:'MCP and hooks installed'})).toBeVisible();
      await button('Explorer').click();
      await expect(page.getByRole('heading', {name:'Portable copy'})).toBeVisible();
      await expect(button('Worktree')).toHaveCount(0);
      await page.getByRole('button', {name: /^Shipping/}).click();
      await expect(page.getByRole('article')).toContainText(revised);
      await button('Project settings').click();
      await button('Delete project').click();
      await button('Delete project data').click();
      await expect(page.getByRole('heading', {name:'Importer'})).toBeVisible();
    } finally {
      rmSync(other, {recursive: true, force: true});
    }
  } finally {
    if (url) await request.post(url + '/delete', {data: {}});
    rmSync(cwd, {recursive: true, force: true});
  }
});

test('a child stays underneath its parent across directory pages', async ({page, request}) => {
  const root = mkdtempSync(join(tmpdir(), 'atlas-tree-'));
  let base: string | undefined;
  try {
    execFileSync('git', ['init', '--quiet', root]);
    const setup = await request.post('/api/projects', {data: {name: 'Hierarchy', root}});
    expect(setup.ok()).toBeTruthy();
    base = '/api/projects/' + (await setup.json()).project.id;
    const changes = Array.from({length: 14}, (_, i) => ({
      specialist: 'Subject ' + i.toString().padStart(2, '0'), kind: 'decision', text: 'Lesson ' + i,
      parent: i === 13 ? 'Subject 00' : undefined
    }));
    const saved = await request.post(base + '/checkpoint', {data: {expectedHead: 'empty', retryKey: 'tree', changes}});
    expect(saved.ok()).toBeTruthy();
    await page.goto('/');
    await page.getByRole('button', {name: 'Hierarchy', exact: true}).click();
    const parent = page.getByRole('button', {name: /^Subject 00/}).locator('..');
    await parent.getByRole('button', {name: /^Subject 13/}).click();
    await expect(page.getByRole('article')).toHaveCount(1);
    await expect(page.getByRole('article')).toContainText('Lesson 13');
  } finally {
    if (base) await request.post(base + '/delete', {data: {}});
    rmSync(root, {recursive: true, force: true});
  }
});

test('repository setup and a minimal Desktop lesson travel to the portable reader', async ({page, request}) => {
  const cwd = mkdtempSync(join(tmpdir(), 'atlas-repository-'));
  const button = (name: string) => page.getByRole('button', {name, exact: true});
  let base: string | undefined;
  try {
    await page.goto('/');
    await button('Add project').click();
    await page.getByLabel('Project folder', {exact: true}).fill(cwd);
    await page.getByLabel('Share knowledge in this repository').check();
    await page.getByLabel('Set up Codex Desktop', {exact: true}).uncheck();
    const response = page.waitForResponse(r => r.url().endsWith('/api/projects') && r.request().method() === 'POST');
    await button('Connect project').click();
    const {project} = await (await response).json();
    base = '/api/projects/' + project.id;
    expect(project.repositoryMode).toBeTruthy();
    await button('I’ve saved the token').click();
    await button('Explorer').click();
    await button('Add lesson').click();
    await page.getByLabel('Specialist', {exact: true}).fill('Build');
    await page.getByRole('textbox', {name: 'Lesson', exact: true}).fill('Activate the incremental build.');
    await page.getByLabel('Checkpoint summary').fill('Build decision');
    await button('Save checkpoint').click();
    await expect(page.getByRole('dialog')).toHaveCount(0);
    const result = execFileSync('python3', ['-I', '.atlas/tools/atlas.py', 'context', 'incremental'], {cwd, encoding:'utf8'});
    expect(JSON.parse(result).records[0].text).toBe('Activate the incremental build.');
  } finally {
    if (base) await request.post(base + '/delete', {data:{}});
    rmSync(cwd, {recursive:true, force:true});
  }
});
