import { expect } from '@playwright/test';
import { existsSync, mkdirSync, mkdtempSync, rmSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { test, openTools } from './folder';

test('a linked worktree opens with its own token, permissions and an explicit checkpoint source', async ({page,request}) => {
  const root = mkdtempSync(join(tmpdir(), 'atlas-worktree-ui-'));
  const first = join(root, 'original');
  const second = join(root, 'detached');
  const button = (name:string) => page.getByRole('button', {name,exact:true});
  const projects: string[] = [];
  try {
    mkdirSync(first);
    const initialized = await request.post('/api/folders', {data:{root:first,initialize:true}});
    expect(initialized.ok()).toBeTruthy();
    const registered = await request.post('/api/projects',{data:{name:'Source',root:first,writable:true}});
    const source = await registered.json();
    const path = '/api/projects/' + source.project.id;
    projects.push(path);
    const save = await request.post(path + '/checkpoint',{data:{expectedHead:'empty',retryKey:'initial',
      changes:[{specialist:'Importer',kind:'decision',text:'Keep the staged check.'}]}});
    expect(save.ok(),await save.text()).toBeTruthy();
    await openTools(page,first);
    await button('Worktree').click();
    await page.getByLabel('Absolute path').fill(second);
    const created = page.waitForResponse(r => r.url().endsWith('/worktree'));
    await button('Create worktree').click();
    const response = await created;
    expect(response.ok(),await response.text()).toBeTruthy();
    const checkout = await response.json();
    projects.unshift('/api/projects/' + checkout.project.id);
    const token = page.getByLabel('ATLAS_PROJECT_TOKEN');
    await expect(token).toHaveValue(checkout.token);
    expect(checkout.token).not.toEqual(source.token);
    await button('I’ve saved the token').click();
    await expect(button('Switch folder')).toHaveAttribute('title', second);
    await expect(page.getByRole('article')).toContainText('Keep the staged check.');
    await expect(page.getByText(/Worktree linked to/)).toContainText(first);
    await button('Project settings').click();
    await expect(page.getByRole('checkbox',{name:/Let Codex save/})).not.toBeChecked();
    await page.getByRole('checkbox',{name:/Let Codex save/}).check();
    await button('Save permissions').click();
    await expect(page.getByText('Project settings saved.')).toBeVisible();
    await page.reload();
    await button('Agent tools').click();
    await button('Project settings').click();
    await expect(page.getByRole('checkbox',{name:/Let Codex save/})).toBeChecked();
    await expect(token).toHaveCount(0);
    expect(existsSync(join(second,'.git'))).toBe(true);
  } finally {
    for (const path of projects) await request.post(path + '/delete', {data:{}});
    rmSync(root, {recursive:true, force:true});
  }
});
