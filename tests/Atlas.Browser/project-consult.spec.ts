import { expect } from '@playwright/test';
import { test, openTools } from './folder';
import { mkdtempSync, rmSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';

test('a consultation requests missing facts and shows eligible local guidance', async ({page, request}) => {
  const folder = mkdtempSync(join(tmpdir(), 'atlas-consult-'));
  const button = (name: string) => page.getByRole('button', {name, exact: true});
  const field = (name: string) => page.getByLabel(name, {exact: true});
  const lesson = 'Use native tray commands.';
  let url: string | undefined;
  try {
    const created = await request.post('/api/projects', {data: {name: 'Desktop', root: folder}});
    expect(created.ok()).toBeTruthy();
    url = '/api/projects/' + (await created.json()).project.id;
    await openTools(page, folder);
    await button('Add lesson').click();
    await field('Specialist').fill('FRAME');
    await field('Lesson').fill(lesson);
    await page.getByText('Conditions and decisions', {exact: true}).click();
    await field('Decision key').fill('frame.tray');
    await field('Outcome').fill('native');
    const requiredFacts = page.getByRole('textbox', {name: 'Required facts (JSON)'});
    await requiredFacts.fill('{"content":["commands"]}');
    await button('Accept and save checkpoint').click();
    await expect(page.getByRole('dialog')).toHaveCount(0);
    await page.getByText('Consult project and attached specialists').click();
    await field('Task').fill('tray');
    const response = page.getByRole('region', {name: 'Consultation results'});
    await button('Consult checkpoints').click();
    await expect(response).toContainText('Missing facts · content');
    await expect(response).not.toContainText(lesson);
    const facts = field('Known facts, one per line');
    await facts.fill('content=html');
    await button('Consult checkpoints').click();
    await expect(response).toContainText('No matching guidance');
    await facts.fill('content=commands');
    await button('Consult checkpoints').click();
    await expect(response).toContainText(lesson);
    await button('View evidence').click();
    await button('Correct lesson').click();
    await expect(field('Decision key')).toHaveValue('frame.tray');
    await expect(requiredFacts).toHaveValue('{"content":["commands"]}');
    await field('Lesson').fill('Use the embedded tray panel.');
    await field('Outcome').fill('embedded');
    await requiredFacts.fill('{"content":["html"]}');
    await field('Evidence origin').fill('Accessibility review');
    await button('Accept and save checkpoint').click();
    await expect(page.getByRole('dialog')).toHaveCount(0);
    await expect(page.getByRole('article')).toContainText('frame.tray → embedded');
    await button('Compare versions').click();
    await expect(page.locator('del')).toContainText(['native', 'commands']);
    await expect(page.locator('ins')).toContainText(['embedded', 'html', 'Accessibility review']);
  } finally {
    if (url) await request.post(url + '/delete', {data: {}});
    rmSync(folder, {recursive: true, force: true});
  }
});
