import { test, expect } from '@playwright/test';
import { execFileSync } from 'node:child_process';
import { mkdirSync, mkdtempSync, rmSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';

test('project specialists emerge across sessions and preserve original turns through curation', async ({page, request}) => {
  const cwd = mkdtempSync(join(tmpdir(), 'atlas-tree-'));
  const button = (name: string) => page.getByRole('button', {name, exact: true});
  const field = (name: string) => page.getByLabel(name, {exact: true});
  const tree = page.getByRole('region', {name: 'Journal groups'});
  const timeline = page.getByRole('region', {name: 'Timeline'});
  const first = 'Keep editor navigation on the left.';
  const next = 'Use editor navigation in the inspector.';
  let url: string | undefined;
  try {
    execFileSync('git', ['init', '--quiet', cwd]);
    mkdirSync(join(cwd, 'src', 'layout'), {recursive: true});
    const create = await request.post('/api/projects', {data: {name: 'Tree demo', root: cwd, captureText: true}});
    expect(create.ok()).toBeTruthy();
    const {agentUrl, project, token} = await create.json();
    url = '/api/projects/' + project.id;
    const emit = async (sessionId: string, kind: string, fields: object) => {
      const res = await request.post(agentUrl + '/agent/v1/project/event', {
        headers: {Authorization: 'Bearer ' + token}, data: {cwd, sessionId, kind, turnId: 'turn', ...fields}});
      expect(res.ok()).toBeTruthy();
    };
    await emit('a', 'UserPromptSubmit', {prompt: first});
    await emit('a', 'PostToolUse', {paths: ['src/layout/left.ts']});
    await emit('a', 'Stop', {answer: 'Using the left edge.'});
    await emit('b', 'UserPromptSubmit', {prompt: next});
    await emit('b', 'PostToolUse', {paths: ['src/layout/inspector.ts']});
    await emit('b', 'Stop', {answer: 'Moving controls into the inspector.'});

    await page.goto('/');
    await button('Tree demo').click();
    await button('Journal').click();
    await expect(tree.getByRole('button', {name: /src\/layout/})).toBeVisible();
    await tree.getByRole('button', {name: /editor navigation/i}).first().click();
    await expect(timeline.getByText(/2 sessions/)).toBeVisible();
    await expect(timeline.getByText(first, {exact: true})).toBeVisible();
    await expect(timeline.getByText(next, {exact: true})).toBeVisible();
    await button('Edit specialist').click();
    await field('Specialist name').fill('Editor controls');
    await page.getByLabel(/Aliases/).fill('Wayfinding\nPanel layout');
    await button('Save specialist').click();
    await expect(timeline.getByText(/Also known as Wayfinding, Panel layout/)).toBeVisible();
    await button('Edit specialist').click();
    await page.getByLabel(/Hide from specialist/).check();
    await button('Save specialist').click();
    await expect(tree.getByText('Editor controls', {exact: false})).toHaveCount(0);
    await button('Show hidden specialists').click();
    await tree.getByRole('button', {name: /Editor controls/}).click();
    await expect(timeline.getByText(/Hidden from specialist matching/)).toBeVisible();
    await button('New specialist').click();
    await field('Specialist name').fill('UI history');
    await field(first).check();
    await button('Save specialist').click();
    await expect(timeline.getByRole('heading', {name: 'UI history'})).toBeVisible();
    await expect(timeline.getByText(next, {exact: true})).toHaveCount(0);
    await button('Edit specialist').click();
    await field(next).check();
    await button('Save specialist').click();

    const newer = timeline.getByRole('article').filter({has: page.getByText(next, {exact: true})});
    await newer.locator('summary').click();
    await expect(newer.getByText('src/layout/inspector.ts')).toBeVisible();
    await newer.getByRole('button', {name: 'Link earlier turn'}).click();
    await page.getByRole('combobox', {name: 'Relationship'}).selectOption('contradicts');
    await page.getByRole('combobox', {name: 'Earlier turn'}).selectOption({label: first});
    await button('Save link').click();
    await button('Conflicts with earlier turn').click();
    await expect(timeline.getByText('Using the left edge.')).toBeVisible();
    await newer.getByRole('button', {name: 'Link earlier turn'}).click();
    await page.getByRole('combobox', {name: 'Relationship'}).selectOption('supersedes');
    await button('Save link').click();
    await expect(button('Replaces earlier turn')).toBeVisible();
    await expect(button('Replaced by later turn')).toBeVisible();

    // Push the original turns beyond the latest page without paying for inference.
    for (let i = 0; i < 100; i++) await emit('later-' + i, 'UserPromptSubmit', {prompt: 'A pending task.'});
    await page.reload();
    await button('Tree demo').click();
    await button('Journal').click();
    await tree.getByRole('button', {name: /UI history/}).click();
    await timeline.getByText(/Earlier sources/).click();
    const {turns} = await (await request.get(url + '/timeline')).json();
    expect(turns.some(t => t.prompt === first)).toBe(false);
    await timeline.getByRole('button', {name: /View source/}).first().click();
    await expect(page.getByRole('dialog').getByText(/editor navigation/)).toBeVisible();
  } finally {
    if (url) await request.post(url + '/delete', {data: {}});
    rmSync(cwd, {recursive: true, force: true});
  }
});
