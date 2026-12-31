import { expect } from '@playwright/test';
import { initialize, test } from './folder';
import { execFileSync } from 'node:child_process';
import { mkdtempSync, readFileSync, readdirSync, rmSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { basename, join } from 'node:path';

test('Desktop and a file-only assistant share one working folder and Git timeline', async ({page}) => {
  const root = mkdtempSync(join(tmpdir(), 'atlas-handoff-'));
  const git = (...args: string[]) => execFileSync('git', ['-C', root, ...args], {encoding: 'utf8'}).trim();
  const record = join(root, '.atlas', 'records', 'cold-start.md');
  const read = () => readFileSync(record, 'utf8');
  const button = (name: string) => page.getByRole('button', {name, exact: true});
  const dialog = page.getByRole('dialog');
  try {
    git('init', '-q');
    await page.addInitScript(path => {
      Object.defineProperty(window, 'frameDesktop', {value: {ready: true,
        call: async (name: string) => name === 'chooseFolder' ? path : null}});
    }, root);
    await page.goto('/');
    await expect(page.getByRole('heading', {name: 'Open an ATLAS folder'})).toBeVisible();
    await page.screenshot({path: 'test-results/atlas/start.png'});
    await button('Browse for folder').click();
    await expect(page.getByLabel('Folder path')).toHaveValue(root);
    await button('Open folder').click();
    await expect(button('Initialize .atlas')).toBeVisible();
    expect(readdirSync(root)).toEqual(['.git']);
    await button('Initialize .atlas').click();
    await button('New record').click();
    for (const [label, value] of Object.entries({
      'Record ID': 'cold-start', Title: 'Keep the tray light', Scope: 'Startup',
      'Reason and limits': 'Defer rendering until first use.', Evidence: 'Startup test',
      'Decision key': 'renderer', Choice: 'lazy',
    })) await dialog.getByLabel(label, {exact: true}).fill(value);
    await button('Save record').click();
    await button('Edit record').click();
    expect(JSON.parse(read().split('---')[1])).not.toHaveProperty('status');
    await dialog.getByLabel('Evidence').fill('Startup test on Linux');
    await button('Save record').click();
    await expect(page.getByRole('article')).toContainText('Startup test on Linux');
    git('add', '.atlas');
    git('-c', 'user.name=Fixture', '-c', 'user.email=test@example.org', 'commit', '-qm', 'Record the tradeoff');
    const head = git('rev-parse', 'HEAD');

    await expect(button('Review')).toHaveCount(0);
    await expect(page.getByLabel('Filter by status')).toHaveCount(0);
    // An assistant edits plain Markdown while Desktop is editing the same record.
    await button('Edit record').click();
    await dialog.getByLabel('Title').fill('This change is stale');
    const amended = read().replace('Keep the tray light', 'Start the renderer on demand');
    writeFileSync(record, amended);
    await button('Save record').click();
    await expect(dialog.getByRole('alert')).toBeVisible();
    expect(read()).toBe(amended);
    await button('Cancel').click();
    await button('Refresh').click();
    await expect(page.getByRole('heading', {name: 'Start the renderer on demand'})).toBeVisible();
    await button('Edit record').click();
    await dialog.getByLabel('Evidence').fill('Startup measurements on Linux and Windows');
    await button('Save record').click();
    await expect(page.getByRole('article')).toContainText('Startup measurements on Linux and Windows');
    const final = read();
    expect(JSON.parse(final.split('---')[1])).not.toHaveProperty('status');
    await page.getByLabel('Search records').fill('nonexistent');
    await button('Search').click();
    await expect(page.getByText('No matching records')).toBeVisible();
    await button('Show all').click();
    await page.keyboard.press('Control+k');
    await expect(page.getByLabel('Search records')).toBeFocused();
    await page.keyboard.type('renderer');
    await button('Search').click();
    await expect(page.getByRole('article')).toContainText('Start the renderer on demand');
    await page.screenshot({path: 'test-results/atlas/folder.png'});
    await button('Timeline').click();
    await page.getByRole('button', {name: /Record the tradeoff/}).click();
    await expect(page.getByRole('heading', {name: 'Keep the tray light'})).toBeVisible();
    await expect(button('Edit record')).toHaveCount(0);
    await expect(button('New record')).toHaveCount(0);
    await button('Compare to current').click();
    await expect(page.locator('ins')).toHaveText(['Start the renderer on demand', 'Startup measurements on Linux and Windows']);
    await page.screenshot({path: 'test-results/atlas/compare-folder.png'});
    await button('Back to working files').click();
    await page.reload();
    await expect(page.getByRole('article')).toContainText('Start the renderer on demand');
    await button('Open folder').click();
    await dialog.getByLabel('Folder path').fill(join(root, '.atlas'));
    await dialog.getByRole('button', {name: 'Open folder', exact: true}).click();
    await expect(dialog).toHaveCount(0);
    await button('Switch folder').click();
    await button('Forget ' + basename(root)).click();
    await button('Forget folder').click();
    await expect(page.getByLabel('Folder path')).toBeVisible();
    expect(git('rev-parse', 'HEAD')).toBe(head);
    expect(git('diff', '--cached', '--name-only')).toBe('');
    expect(read()).toBe(final);
  } finally { rmSync(root, {recursive: true, force: true}); }
});

test('records keep questions searchable and connect old wording to the new decision', async ({page}) => {
  const root = mkdtempSync(join(tmpdir(), 'atlas-correction-'));
  const button = (name: string) => page.getByRole('button', {name, exact:true});
  const article = page.getByRole('article');
  const dialog = page.getByRole('dialog');
  const result = page.getByRole('region', {name:'Consultation results'});
  try {
    await initialize(page, root);
    const original = {schema:1, id:'access', scope:'Venue', kind:'decision', title:'Side entrance',
      key:'entrance', choice:'side', origin:'fixture', evidence:'Old floor plan'};
    writeFileSync(join(root, '.atlas', 'records', 'access.md'), '---\n' + JSON.stringify(original) + '\n---\n\nUse the turnstile.\n');
    await button('Refresh').click();
    await expect(article).toContainText('Use the turnstile.');

    await button('New record').click();
    await dialog.getByLabel('Kind').selectOption('correction');
    await dialog.getByText('Specialists and conditions').click();
    for (const [name,value] of Object.entries({'Record ID':'ramp', Title:'Main entrance', Scope:'Venue',
      'Reason and limits':'Use the ramp.', Evidence:'New floor plan', 'Decision key':'entrance',
      Choice:'main', Supersedes:'access'}))
      await dialog.getByLabel(name, {exact:true}).fill(value);
    await button('Save record').click();
    await article.getByRole('button', {name:'access'}).click();
    await expect(article).toContainText('Replaced by');
    await article.getByRole('button', {name:'ramp'}).click();
    await expect(article).toContainText('Use the ramp.');
    await button('Consult').click();
    await page.getByLabel('Task').fill('turnstile');
    await button('Get guidance').click();
    await expect(result).toContainText('Use the ramp.');
    await expect(result).not.toContainText('Use the turnstile.');

    await button('Records').click();
    await button('New record').click();
    await dialog.getByLabel('Kind').selectOption('question');
    await expect(dialog.getByLabel('Decision key')).toHaveCount(0);
    for (const [name,value] of Object.entries({'Record ID':'weather', Title:'Move indoors?', Scope:'Venue',
      'Reason and limits':'Will rain affect arrival?', Evidence:'Forecast'}))
      await dialog.getByLabel(name, {exact:true}).fill(value);
    await button('Save record').click();
    await expect(article).toContainText('Open question');
    await page.getByLabel('Search records').fill('Forecast');
    await button('Search').click();
    await expect(page.getByText('1 record', {exact:true})).toBeVisible();
    await expect(article).toContainText('Move indoors?');
    await button('Consult').click();
    await page.getByLabel('Task').fill('Forecast');
    await button('Get guidance').click();
    await expect(result).toContainText('No matching guidance');
  } finally { rmSync(root, {recursive:true, force:true}); }
});
