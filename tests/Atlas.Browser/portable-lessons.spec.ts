import { test, expect } from '@playwright/test';
import { existsSync, mkdtempSync, readFileSync, rmSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';

test('the owner can opt into portable Markdown without publishing private checkpoints', async ({page, request}) => {
  const root = mkdtempSync(join(tmpdir(), 'atlas-portable-'));
  const setup = await request.post('/api/projects', {data: {name: 'Museum', root}});
  expect(setup.ok()).toBeTruthy();
  const path = '/api/projects/' + (await setup.json()).project.id;
  try {
    await page.goto('/?legacy=1');
    const button = (name: string) => page.getByRole('button', {name, exact: true});
    await button('Museum').click();
    await button('Project settings').click();
    await button('Open portable expertise').click();
    await expect(button('Initialize .atlas')).toBeVisible();
    expect(existsSync(join(root, '.atlas'))).toBe(false);
    await button('Initialize .atlas').click();
    const panel = page.getByRole('region', {name: 'Portable expertise'});
    await panel.getByText('Propose a decision', {exact: true}).click();
    for (const [label, value] of Object.entries({'Record ID': 'loan', Scope: 'Storage', 'Decision title': 'Loan conditions',
      'Reason and limits': 'Check humidity first.', Evidence: 'Loan handbook'}))
      await panel.getByLabel(label, {exact: true}).fill(value);
    await button('Save proposal').click();
    await expect(panel).toContainText('Loan conditions · proposed');
    const lesson = readFileSync(join(root, '.atlas', 'records', 'loan.md'), 'utf-8');
    expect(lesson).toContain('"status": "proposed"');
    expect(lesson).toContain('Check humidity first.');
    await expect(page.getByLabel('Local branch head')).toHaveValue('empty');
  } finally {
    await request.post(path + '/delete', {data: {}});
    rmSync(root, {recursive: true, force: true});
  }
});
