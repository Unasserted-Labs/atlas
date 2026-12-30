import { expect, type Page } from '@playwright/test';
import { test } from './folder';
import { mkdtempSync, rmSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';

// Exercise React against the public FRAME interface. The packaged test covers the native channel.
async function desktop(page: Page, ready: boolean) {
  const calls: string[] = [];
  const answers = ['/fixtures/Garden Planner', null, 'C:\\Fixtures\\Another', '/fixtures/Archive'];
  await page.exposeFunction('nativeCall', (command: string, ...extra: unknown[]) => {
    expect(extra).toHaveLength(0);
    calls.push(command);
    if (command === 'chooseFolder') return answers.shift();
    if (command === 'openBrowser' && calls.filter(c => c === command).length === 1) return null;
    return 'ok';
  });
  await page.addInitScript(flag => {
    const host = window as Window & { nativeCall?: (name: string) => Promise<string | null> };
    Object.defineProperty(window, 'frameDesktop', {value: {ready: flag, call: host.nativeCall}});
  }, ready);
  await page.goto('/');
  return calls;
}

test('a late desktop connection enables both pickers and preserves edits on cancel', async ({page}) => {
  const calls = await desktop(page, false);
  const browse = page.getByRole('button', {name: 'Browse for folder'});
  const root = page.getByLabel('Folder path', {exact: true});
  await expect(browse).toHaveCount(0);
  await page.evaluate(() => {
    const host = window as Window & { frameDesktop?: {ready: boolean} };
    host.frameDesktop!.ready = true;
    window.dispatchEvent(new Event('frame-ready'));
    window.dispatchEvent(new Event('frame-ready'));
  });
  await expect.poll(() => [...calls]).toEqual(['mounted']);
  await browse.click();
  await expect(root).toHaveValue('/fixtures/Garden Planner');
  await root.fill('Keep on cancel');
  await browse.click();
  await expect(browse).toBeEnabled();
  await expect(root).toHaveValue('Keep on cancel');
  await browse.click();
  await expect(root).toHaveValue('C:\\Fixtures\\Another');
  await page.route('**/api/folders', route => route.fulfill({json: {needsInit:true}}));
  await page.getByRole('button', {name:'Open folder'}).click();
  await page.getByText('Start from an existing expertise repository').click();
  const name = page.getByLabel('Project name');
  await expect(name).toHaveValue('Another');
  await name.fill('Inventory demo');
  await page.getByRole('button', {name: 'Browse for expertise repository'}).click();
  await expect(page.getByLabel('Local path to trusted expertise repository')).toHaveValue('/fixtures/Archive');
  await expect(name).toHaveValue('Inventory demo');
  expect(calls).toEqual(['mounted', 'chooseFolder', 'chooseFolder', 'chooseFolder', 'chooseFolder']);
});

test('desktop actions send only named commands and preserve WebView editing shortcuts', async ({page}) => {
  const calls = await desktop(page, true);
  await page.setViewportSize({width: 980, height: 800});
  const open = page.getByRole('button', {name: 'Open in browser'});
  await open.click();
  await expect(page.getByRole('alert')).toContainText('Could not open your browser.');
  await open.click();
  await expect(page.getByRole('alert')).toHaveCount(0);
  await page.getByRole('button', {name: 'Window controls'}).click();
  await page.getByRole('button', {name: /Zoom in/}).click();
  await page.keyboard.press('Escape');
  const name = page.getByLabel('Folder path');
  await name.fill('Old name');
  await name.press('Control+a');
  await name.press('N');
  await expect(name).toHaveValue('N');
  for (const key of ['Control+=', 'Control+-', 'Control+0', 'F11', 'Control+q']) await page.keyboard.press(key);
  await expect.poll(() => [...calls]).toEqual([
    'mounted', 'openBrowser', 'openBrowser', 'zoomIn', 'zoomIn', 'zoomOut', 'resetZoom', 'fullScreen', 'quit'
  ]);
  await page.keyboard.press('Control+r');
  await expect.poll(() => calls.filter(c => c === 'mounted').length).toBe(2);
});

test('browser mode keeps desktop-only controls hidden and leaves shortcuts alone', async ({page}) => {
  await page.goto('/');
  const ignored = await page.evaluate(() => {
    window.dispatchEvent(new Event('frame-ready'));
    return window.dispatchEvent(new KeyboardEvent('keydown', {key: 'q', ctrlKey: true, cancelable: true}));
  });
  expect(ignored).toBe(true);
  await expect(page.getByRole('button', {name: /Window controls|Open in browser|Browse for/})).toHaveCount(0);
});

test('attachment setup uses the desktop picker and keeps the selected path on cancel', async ({page, request}) => {
  const root = mkdtempSync(join(tmpdir(), 'atlas-attachment-picker-'));
  let url: string | undefined;
  try {
    const setup = await request.post('/api/projects', {data: {name: 'Attachments', root}});
    expect(setup.ok()).toBeTruthy();
    url = '/api/projects/' + (await setup.json()).project.id;
    const result = await request.post('/api/folders',{data:{root,initialize:true}});
    expect(result.ok()).toBeTruthy();
    const calls = await desktop(page, true);
    const button = (name: string) => page.getByRole('button', {name, exact: true});
    await button('Agent tools').click();
    await button('Project settings').click();
    await button('Attach expertise').click();
    const browse = button('Browse for expertise repository');
    const field = page.getByLabel('Local path to trusted expertise repository');
    await browse.click();
    await expect(field).toHaveValue('/fixtures/Garden Planner');
    await browse.click();
    await expect(browse).toBeEnabled();
    await expect(field).toHaveValue('/fixtures/Garden Planner');
    expect(calls).toEqual(['mounted', 'chooseFolder', 'chooseFolder']);
    await button('Cancel').click();
  } finally {
    if (url) await request.post(url + '/delete', {data: {}});
    rmSync(root, {recursive: true, force: true});
  }
});
