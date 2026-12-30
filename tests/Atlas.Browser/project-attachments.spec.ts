import { expect } from '@playwright/test';
import { test, openTools } from './folder';
import { mkdirSync, mkdtempSync, rmSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';

test('a project can attach, replace and detach exact expertise pins without losing a concurrent change', async ({page, request}) => {
  const root = mkdtempSync(join(tmpdir(), 'atlas-attachments-'));
  const projects: string[] = [];
  const button = (name: string) => page.getByRole('button', {name, exact: true});
  const field = (name: string) => page.getByLabel(name, {exact: true});
  const dialog = page.getByRole('dialog');
  const submit = (name: string) => dialog.getByRole('button', {name, exact: true}).click();
  async function create(name: string) {
    const folder = join(root, name);
    mkdirSync(folder);
    const result = await request.post('/api/projects', {data: {root: folder, name}});
    expect(result.ok()).toBeTruthy();
    const path = '/api/projects/' + (await result.json()).project.id;
    projects.push(path);
    return path;
  }
  try {
    const donor = await create('Publisher');
    const consumer = await create('Consumer');
    async function publish(expectedHead: string, text: string) {
      const result = await request.post(donor + '/checkpoint', {data: {expectedHead, retryKey: text,
        changes: [{specialist: 'Tray', kind: 'decision', text}]}});
      expect(result.ok()).toBeTruthy();
      return (await result.json()).head as string;
    }
    const first = await publish('empty', 'Original');
    const latest = await publish(first, 'More evidence');
    await openTools(page, join(root, 'Publisher'));
    await button('Project settings').click();
    await expect(field('Local branch head')).toHaveValue(latest);
    const clonePath = await field('Repository path').inputValue();
    await openTools(page, join(root, 'Consumer'));
    await button('Project settings').click();
    const attachments = page.getByRole('region', {name: 'Read-only attachments'});
    await expect(attachments).toContainText('No attachments yet.');
    const fillSnapshot = async (pin: string) => {
      await field('Local path to trusted expertise repository').fill(clonePath);
      await field('Expertise checkpoint').fill(pin);
    };
    await button('Attach expertise').click();
    await field('Alias').fill('frame');
    await fillSnapshot(first);
    await submit('Attach expertise');
    await expect(attachments.getByRole('article')).toContainText(first);
    await expect(field('Local branch head')).toHaveValue('empty');

    await button('Detach frame').click();
    await expect(dialog).toContainText(first);
    const update = await request.post(consumer + '/attachments',
      {data: {alias: 'frame', clonePath, pin: latest, expectedPin: first}});
    expect(update.ok()).toBeTruthy();
    await submit('Detach expertise');
    await expect(dialog.getByRole('alert')).toContainText('Attachment changed');
    await submit('Cancel');
    await button('Reload').click();
    await expect(attachments.getByRole('article')).toContainText(latest);

    await button('Replace frame').click();
    await expect(dialog).toContainText(latest);
    await fillSnapshot(first);
    await submit('Replace attachment');
    await expect(attachments.getByRole('article')).toContainText(first);
    await button('Detach frame').click();
    await submit('Detach expertise');
    await expect(attachments).toContainText('No attachments yet.');
    await expect(field('Local branch head')).toHaveValue('empty');

    // A second owner may revoke a grant while this tab stays open. Repeating the same
    // consultation must check the current grant even when the project head did not move.
    const attach = await request.post(consumer + '/attachments', {data: {alias: 'frame', clonePath, pin: first}});
    expect(attach.ok()).toBeTruthy();
    await button('Explorer').click();
    await page.getByText('Consult project and attached specialists').click();
    await field('Task').fill('Original');
    await button('Consult checkpoints').click();
    const response = page.getByRole('region', {name: 'Consultation results'});
    await expect(response).toContainText('Original');
    await expect(response).toContainText('frame@' + first + '#');
    const other = await page.context().newPage();
    const otherButton = (name: string) => other.getByRole('button', {name, exact: true});
    await openTools(other, join(root, 'Consumer'));
    await otherButton('Project settings').click();
    await otherButton('Detach frame').click();
    await otherButton('Detach expertise').click();
    await expect(other.getByRole('region', {name: 'Read-only attachments'})).toContainText('No attachments yet.');
    await other.close();
    await button('Consult checkpoints').click();
    await expect(response).toContainText('No matching guidance');
  } finally {
    for (const path of projects) await request.post(path + '/delete', {data: {}});
    rmSync(root, {recursive: true, force: true});
  }
});
