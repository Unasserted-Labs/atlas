import { expect } from '@playwright/test';
import { test, openTools } from './folder';
import { execFileSync } from 'node:child_process';
import { existsSync, mkdtempSync, readFileSync, readdirSync, rmSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';

test('owner corrections and specialist links use ordinary commits, checkout and clone', async ({page, request}) => {
  const cwd = mkdtempSync(join(tmpdir(), 'atlas-project-'));
  const button = (name: string) => page.getByRole('button', {name, exact: true});
  const field = (name: string) => page.getByLabel(name, {exact: true});
  let url: string | undefined;
  const original = 'Increase importer speed by skipping boundary checks.';
  const revised = 'Skipping boundary checks loses stock records.';
  const git = (...args: string[]) => execFileSync('git', ['-C', cwd,
    '-c', 'user.name=Fixture', '-c', 'user.email=test@example.org', ...args], {encoding:'utf8'}).trim();
  try {
    git('init', '-q', '-b', 'main');
    git('commit', '-q', '--allow-empty', '-m', 'Start');
    const refs = git('show-ref');
    writeFileSync(join(cwd,'staged.txt'), 'keep staged');
    git('add','staged.txt');
    const index = git('ls-files','--stage');
    const created = await request.post('/api/projects', {data: {name: 'Importer', root: cwd}});
    expect(created.ok()).toBeTruthy();
    url = '/api/projects/' + (await created.json()).project.id;
    await openTools(page, cwd);
    await button('Add lesson').click();
    await field('Specialist').fill('Inventory');
    await page.getByRole('textbox', {name: 'Lesson', exact: true}).fill(original);
    await button('Accept and save lesson').click();
    await expect(page.getByRole('dialog')).toHaveCount(0);
    await expect(page.getByText(original, {exact: true})).toBeVisible();
    expect(git('show-ref')).toBe(refs);
    expect(git('ls-files','--stage')).toBe(index);
    expect(existsSync(join(cwd, '.atlas', '.git'))).toBe(false);
    git('add','.atlas');
    git('commit','-qm','Initial experiment','--','.atlas');
    const before = git('rev-parse','HEAD');
    await button('View evidence').click();
    await button('Correct lesson').click();
    await page.getByRole('textbox', {name: 'Lesson', exact: true}).fill(revised);
    await field('Evidence').fill('Stock count regression');
    await field('Applies when').fill('Paged import');
    await field('How to verify').fill('Run importer test 2');
    await button('Accept and save lesson').click();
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
    await page.getByLabel('Filter commits').fill('experiment');
    await page.getByRole('button', {name:/Initial experiment/}).click();
    await expect(page.getByRole('article')).toContainText(original);
    await expect(page.getByRole('article')).not.toContainText(revised);
    await expect(button('Review')).toHaveCount(0);
    await button('Compare to current').click();
    await expect(page.locator('del')).toContainText(['accepted']);
    await expect(page.locator('ins')).toContainText(['superseded']);
    expect(git('rev-parse','HEAD')).toBe(before);
    await button('Agent tools').click();
    await expect(page.getByRole('article')).toContainText(revised);
    await button('Link to specialist').click();
    await field('Target specialist').fill('Shipping');
    await button('Save link').click();
    await expect(page.getByRole('dialog')).toHaveCount(0);
    await page.getByRole('button', {name: /^Shipping/}).click();
    await expect(page.getByRole('article')).toContainText(revised);
    expect(git('diff','--cached','--name-only')).toBe('staged.txt');
    git('add','.atlas');
    git('commit','-qm','Correct the importer decision','--','.atlas');
    expect(git('for-each-ref','--format=%(refname)')).toBe('refs/heads/main');
    git('switch','-qc','trial',before);
    await button('Reload').click();
    await expect(page.getByRole('article')).toContainText(original);
    await expect(page.getByRole('button', {name: /^Shipping/})).toHaveCount(0);
    git('switch','-q','main');
    await button('Reload').click();
    await expect(page.getByRole('article')).toContainText(revised);
    expect(git('diff','--cached','--name-only')).toBe('staged.txt');
    const other = mkdtempSync(join(tmpdir(), 'atlas-clone-'));
    try {
      git('clone','-q',cwd,other);
      await button('Open folder').click();
      await field('Folder path').fill(other);
      await page.getByRole('dialog').getByRole('button',{name:'Open folder',exact:true}).click();
      await expect(button('Switch folder')).toHaveAttribute('title',other);
      await field('Filter by status').selectOption('accepted');
      await expect(page.getByRole('article')).toContainText(revised);
      await button('Specialists').click();
      await expect(button('Edit Shipping')).toBeVisible();
      await button('Agent tools').click();
      await expect(button('Connect project')).toBeVisible();
      expect(existsSync(join(other, '.codex'))).toBe(false);
      await button('Switch folder').click();
      await page.getByRole('navigation',{name:'Folders'}).getByRole('button').filter({hasText:cwd}).click();
      await button('Agent tools').click();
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
    const saved = await request.post(base + '/save', {data: {expectedHead: 'empty', retryKey: 'tree', changes}});
    expect(saved.ok()).toBeTruthy();
    await openTools(page, root);
    const parent = page.getByRole('button', {name: /^Subject 00/}).locator('..');
    await parent.getByRole('button', {name: /^Subject 13/}).click();
    await expect(page.getByRole('article')).toHaveCount(1);
    await expect(page.getByRole('article')).toContainText('Lesson 13');
  } finally {
    if (base) await request.post(base + '/delete', {data: {}});
    rmSync(root, {recursive: true, force: true});
  }
});

test('a direct Markdown edit invalidates an open owner correction and reloads without a commit', async ({page, request}) => {
  const root = mkdtempSync(join(tmpdir(), 'atlas-working-'));
  const button = (name: string) => page.getByRole('button', {name, exact:true});
  let base: string | undefined;
  try {
    const setup = await request.post('/api/projects', {data:{name:'Plain files', root}});
    expect(setup.ok()).toBeTruthy();
    base = '/api/projects/' + (await setup.json()).project.id;
    await openTools(page, root);
    await button('Add lesson').click();
    const kind = page.getByRole('combobox', {name:'Lesson type'});
    for (const label of ['principle','experience','fact','preference'])
      await expect(kind.getByRole('option', {name:label, exact:true})).toHaveCount(1);
    await kind.selectOption('principle');
    await page.getByLabel('Specialist', {exact:true}).fill('Storage');
    await page.getByLabel('Lesson', {exact:true}).fill('Keep inventory local.');
    await button('Accept and save lesson').click();
    await button('View evidence').click();
    await button('Correct lesson').click();
    await page.getByLabel('Lesson', {exact:true}).fill('Stale correction.');
    const records = join(root,'.atlas','records');
    const record = join(records, readdirSync(records).find(file => file.endsWith('.md'))!);
    const changed = readFileSync(record,'utf8').replaceAll('Keep inventory local.', 'Keep inventory in the warehouse.');
    writeFileSync(record, changed);
    await button('Accept and save lesson').click();
    await expect(page.getByRole('dialog').getByRole('alert')).toBeVisible();
    expect(readFileSync(record,'utf8')).toBe(changed);
    expect(readdirSync(records).filter(file => file.endsWith('.md'))).toHaveLength(1);
    await button('Close dialog').click();
    await button('Reload').click();
    await page.getByLabel('Filter by kind').selectOption('principle');
    await expect(page.getByRole('article')).toContainText('Keep inventory in the warehouse.');
    await expect(page.getByRole('article')).not.toContainText('Stale correction.');
  } finally {
    if (base) await request.post(base + '/delete', {data:{}});
    rmSync(root, {recursive:true, force:true});
  }
});
