import { expect } from '@playwright/test';
import { existsSync, mkdtempSync, readFileSync, rmSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { test } from './folder';

test('opening a connected folder never imports private data or accepts an ordinary proposal', async ({page, request}) => {
  const root = mkdtempSync(join(tmpdir(), 'atlas-portable-'));
  const setup = await request.post('/api/projects', {data: {name: 'Museum', root}});
  expect(setup.ok()).toBeTruthy();
  const path = '/api/projects/' + (await setup.json()).project.id;
  try {
    const button = (name: string) => page.getByRole('button', {name, exact: true});
    await page.goto('/');
    await page.getByLabel('Folder path').fill(root);
    await button('Open folder').click();
    await expect(button('Initialize .atlas')).toBeVisible();
    expect(existsSync(join(root, '.atlas'))).toBe(false);
    await button('Initialize .atlas').click();
    await expect(page.getByRole('heading',{name:'No records yet'})).toBeVisible();
    await button('New proposal').click();
    const panel = page.getByRole('dialog');
    for (const [label, value] of Object.entries({'Record ID': 'loan', Scope: 'Storage', Title: 'Loan conditions',
      'Reason and limits': 'Check humidity first.', Evidence: 'Loan handbook'}))
      await panel.getByLabel(label, {exact: true}).fill(value);
    await button('Save proposal').click();
    await expect(page.getByRole('article')).toContainText('Loan conditions');
    const read = () => readFileSync(join(root, '.atlas', 'records', 'loan.md'), 'utf-8');
    const lesson = read();
    expect(lesson).toContain('"status": "proposed"');
    expect(lesson).toContain('Check humidity first.');
    await button('Agent tools').click();
    await button('Project settings').click();
    await expect(page.getByRole('heading',{name:'Connected folder'}).locator('..')).toContainText(root);
    await expect(page.getByLabel('Local branch head')).toHaveCount(0);
    await expect(button('Attach expertise')).toHaveCount(0);
    await button('Explorer').click();
    await expect(page.getByText(/No matching lessons/)).toBeVisible();
    await expect(page.getByRole('article')).toHaveCount(0);
    await page.getByRole('checkbox',{name:/Include/}).check();
    await expect(page.getByRole('article')).toContainText('Check humidity first.');
    await expect(page.getByRole('article')).toContainText('proposed');
    await expect(button('Link to specialist')).toHaveCount(0);
    await button('View evidence').click();
    await expect(page.getByRole('dialog')).toContainText('Check humidity first.');
    await expect(button('Correct lesson')).toHaveCount(0);
    await button('Close dialog').click();
    await button('Graph').click();
    await expect(page.getByLabel('Specialists and lessons')).toBeVisible();
    await expect(button('Check humidity first.')).toHaveCount(0);
    await button('Records').click();
    await expect(page.getByRole('article')).toContainText('proposed');
    expect(read()).toBe(lesson);
  } finally {
    await request.post(path + '/delete', {data: {}});
    rmSync(root, {recursive: true, force: true});
  }
});

test('previous private connections offer a preview without migrating or opening automatically', async ({page}) => {
  await page.route('**/api/migrations', route => route.fulfill({json:{
    projects:[{name:'Old project', root:'/fixtures/demo', source:'/fixtures/old/expertise.git'}],
  }}));
  await page.goto('/?legacy=1');
  await expect(page.getByText('Legacy library')).toHaveCount(0);
  await page.getByRole('button', {name:'Review migration'}).click();
  const dialog = page.getByRole('dialog');
  await expect(dialog).toContainText('Old project');
  await expect(dialog).toContainText('/fixtures/old/expertise.git');
  await expect(dialog).toContainText('Atlas migrate --from');
  await expect(dialog).toContainText('--apply');
  await page.keyboard.press('Escape');
  await expect(page.getByRole('heading',{name:'Open an ATLAS folder'})).toBeVisible();
});
