import { expect } from '@playwright/test';
import { test } from './folder';
import { execFileSync } from 'node:child_process';
import { existsSync, mkdtempSync, readFileSync, readdirSync, rmSync, writeFileSync } from 'node:fs';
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
    await button('New proposal').click();
    for (const [label, value] of Object.entries({
      'Record ID': 'cold-start', Title: 'Keep the tray light', Scope: 'Startup',
      'Reason and limits': 'Defer rendering until first use.', Evidence: 'Startup test',
      'Decision key': 'renderer', Choice: 'lazy',
    })) await dialog.getByLabel(label, {exact: true}).fill(value);
    await button('Save proposal').click();
    await button('Edit proposal').click();
    expect(read()).toContain('"status": "proposed"');
    await dialog.getByLabel('Evidence').fill('Startup test on Linux');
    await button('Save proposal').click();
    await expect(page.getByRole('article')).toContainText('Startup test on Linux');
    git('add', '.atlas');
    git('-c', 'user.name=Fixture', '-c', 'user.email=test@example.org', 'commit', '-qm', 'Record the tradeoff');
    const head = git('rev-parse', 'HEAD');

    // An assistant edits plain Markdown while a reviewer has the original open.
    await button('Review').click();
    const amended = read().replace('Keep the tray light', 'Start the renderer on demand');
    writeFileSync(record, amended);
    await dialog.getByLabel('New status').selectOption('accepted');
    await button('Save review').click();
    await expect(dialog.getByRole('alert')).toBeVisible();
    expect(read()).toBe(amended);
    await button('Cancel').click();
    await button('Refresh').click();
    await expect(page.getByRole('heading', {name: 'Start the renderer on demand'})).toBeVisible();
    await button('Review').click();
    await dialog.getByLabel('New status').selectOption('accepted');
    await button('Save review').click();
    await expect(page.getByRole('article')).toContainText('accepted');
    expect(read()).toContain('"status": "accepted"');
    const final = read();
    await page.getByLabel('Filter by status').selectOption('proposed');
    await expect(page.getByText('No matching records')).toBeVisible();
    await button('Show all').click();
    await page.getByLabel('Search records').fill('renderer');
    await button('Search').click();
    await expect(page.getByRole('article')).toContainText('Start the renderer on demand');
    await page.screenshot({path: 'test-results/atlas/folder.png'});
    await button('Timeline').click();
    await page.getByRole('button', {name: /Record the tradeoff/}).click();
    await expect(page.getByRole('heading', {name: 'Keep the tray light'})).toBeVisible();
    await expect(button('Review')).toHaveCount(0);
    await expect(button('New proposal')).toHaveCount(0);
    await button('Compare to current').click();
    await expect(page.locator('ins')).toHaveText(['Start the renderer on demand', 'accepted']);
    await page.screenshot({path: 'test-results/atlas/compare-folder.png'});
    await button('Back to working files').click();
    await expect(button('Legacy library')).toHaveCount(0);
    await button('Agent tools').click();
    await expect(button('Connect project')).toBeVisible();
    await expect(page.getByLabel('Project name')).toHaveValue(basename(root));
    await button('Records').click();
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
    expect(existsSync(join(root, '.codex'))).toBe(false);
    expect(read()).toBe(final);
  } finally { rmSync(root, {recursive: true, force: true}); }
});
