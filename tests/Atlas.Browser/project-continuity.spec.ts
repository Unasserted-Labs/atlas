import { test, expect } from '@playwright/test';
import { execFileSync } from 'node:child_process';
import { mkdtempSync, rmSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';

test('a project captures local turns, explains recall and can be paused or deleted', async ({page, request}) => {
  const cwd = mkdtempSync(join(tmpdir(), 'atlas-checkout-'));
  const button = (name: string) => page.getByRole('button', {name, exact: true});
  try {
    execFileSync('git', ['init', '--quiet', '--initial-branch=editor', cwd]);
    await page.goto('/');
    await page.getByLabel('Project name').fill('Simulation');
    await page.getByLabel('Absolute path to Git root').fill(cwd);
    await expect(page.getByRole('checkbox', {name: /Allow ATLAS to save/})).not.toBeChecked();
    await page.getByRole('checkbox', {name: /Allow ATLAS to save/}).check();
    const created = page.waitForResponse(r => r.url().endsWith('/api/projects') && r.request().method() === 'POST');
    await button('Connect project').click();
    const {agentUrl} = await (await created).json();
    const token = await page.getByLabel('ATLAS_PROJECT_TOKEN').inputValue();
    expect(token).toMatch(/^atlas_project_/);
    await expect(page.locator('pre')).toContainText('--project-mcp');
    await expect(page.locator('pre')).not.toContainText(token);
    await button('I’ve saved the token').click();
    await expect(page.getByLabel('ATLAS_PROJECT_TOKEN')).toHaveCount(0);
    await button('Journal').click();
    await expect(page.getByText(/No turns captured yet/)).toBeVisible();

    const headers = {Authorization: 'Bearer ' + token};
    const event = (sessionId: string, kind: string, fields: object) =>
      request.post(agentUrl + '/agent/v1/project/event', {headers, data: {cwd, sessionId, kind, turnId: 'turn1', ...fields}});
    const prompt = 'Keep the Box3D solver for collision detection.';
    expect((await event('first', 'UserPromptSubmit', {prompt})).ok()).toBeTruthy();
    expect((await event('first', 'Stop', {answer: 'The collision detection implementation will keep Box3D.'})).ok()).toBeTruthy();
    const next = await event('second', 'UserPromptSubmit', {prompt: 'Update Box3D solver collision detection.'});
    expect(next.ok()).toBeTruthy();
    const {receipt} = await next.json();
    expect(receipt).toBeTruthy();
    expect((await request.post(agentUrl + '/agent/v1/project/recall', {headers, data: {receipt}})).ok()).toBeTruthy();

    await button('Refresh').click();
    await expect(page.getByText(prompt, {exact: true})).toBeVisible();
    const source = page.getByRole('article').filter({has: page.getByText(prompt, {exact: true})});
    await expect(source).toContainText('editor');
    const recall = page.getByRole('article').filter({hasText: 'Update Box3D'});
    await recall.locator('summary').click();
    await expect(recall.getByText('Selected sources')).toBeVisible();
    await expect(recall.getByText(/Fetched at/)).toBeVisible();

    await recall.getByRole('button', {name: /View source/}).click();
    await expect(source.getByText(/implementation will keep Box3D/)).toBeVisible();
    await button('Pause access').click();
    await expect(button('Resume access')).toBeVisible();
    await page.reload();
    await button('Journal').click();
    await expect(button('Resume access')).toBeVisible();
    await expect(page.getByLabel('ATLAS_PROJECT_TOKEN')).toHaveCount(0);
    await expect(page.getByText(prompt, {exact: true})).toBeVisible();
    await button('Resume access').click();
    await expect(button('Pause access')).toBeVisible();
    await button('Codex Desktop').click();
    await button('Replace project token').click();
    await button('Replace token').click();
    await expect(page.getByLabel('ATLAS_PROJECT_TOKEN')).toBeVisible();
    expect(await page.getByLabel('ATLAS_PROJECT_TOKEN').inputValue()).not.toBe(token);
    expect((await event('old', 'UserPromptSubmit', {prompt})).status()).toBe(401);
    await button('I’ve saved the token').click();
    await button('Project settings').click();
    await button('Delete project').click();
    await button('Cancel').click();
    await button('Journal').click();
    await expect(page.getByText(prompt, {exact: true})).toBeVisible();
    await button('Project settings').click();
    await button('Delete project').click();
    await button('Delete project data').click();
    await expect(page.getByLabel('Project name')).toBeVisible();
    await expect(page.getByText(prompt, {exact: true})).toHaveCount(0);
  } finally {
    rmSync(cwd, {recursive: true, force: true});
  }
});
