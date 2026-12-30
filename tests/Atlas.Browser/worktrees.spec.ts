import { execFileSync } from 'node:child_process';
import { expect } from '@playwright/test';
import { existsSync, mkdirSync, mkdtempSync, rmSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { test, openTools } from './folder';

test('an existing Git worktree can opt into its own agent access without modifying branches or refs', async ({page,request}) => {
  const root = mkdtempSync(join(tmpdir(), 'atlas-worktree-ui-'));
  const first = join(root, 'original');
  const second = join(root, 'detached');
  const button = (name:string) => page.getByRole('button', {name,exact:true});
  const projects: string[] = [];
  try {
    mkdirSync(first);
    const git = (...args:string[]) => execFileSync('git', ['-C',first,...args], {encoding:'utf8'}).trim();
    const initialized = await request.post('/api/folders', {data:{root:first,initialize:true}});
    expect(initialized.ok()).toBeTruthy();
    const registered = await request.post('/api/projects',{data:{name:'Source',root:first,writable:true}});
    const source = await registered.json();
    const path = '/api/projects/' + source.project.id;
    projects.push(path);
    const save = await request.post(path + '/save',{data:{expectedHead:'empty',retryKey:'initial',
      changes:[{specialist:'Importer',kind:'decision',text:'Keep the staged check.'}]}});
    expect(save.ok(),await save.text()).toBeTruthy();
    git('add','.atlas');
    git('-c','user.name=Fixture','-c','user.email=fixture@example.org','commit','-qm','Add specialist');
    git('worktree','add','--quiet','--detach',second,'HEAD');
    const refs = git('show-ref');
    await openTools(page,second);
    await expect(page.getByRole('checkbox', {name:'Set up Codex Desktop'})).not.toBeChecked();
    const created = page.waitForResponse(r => r.url().endsWith('/api/projects') && r.request().method() === 'POST');
    await button('Connect project').click();
    const response = await created;
    expect(response.ok(),await response.text()).toBeTruthy();
    const checkout = await response.json();
    projects.unshift('/api/projects/' + checkout.project.id);
    const token = page.getByLabel('ATLAS_PROJECT_TOKEN');
    await expect(token).toHaveValue(checkout.token);
    expect(checkout.token).not.toEqual(source.token);
    await button('I’ve saved the token').click();
    await expect(button('Switch folder')).toHaveAttribute('title', second);
    await button('Explorer').click();
    await expect(page.getByRole('article')).toContainText('Keep the staged check.');
    await expect(button('Worktree')).toHaveCount(0);
    await button('Project settings').click();
    await expect(page.getByRole('checkbox',{name:/Let connected agents save/})).not.toBeChecked();
    await page.getByRole('checkbox',{name:/Let connected agents save/}).check();
    await button('Save permissions').click();
    await expect(page.getByText('Project settings saved.')).toBeVisible();
    await page.reload();
    await button('Agent tools').click();
    await button('Project settings').click();
    await expect(page.getByRole('checkbox',{name:/Let connected agents save/})).toBeChecked();
    await expect(token).toHaveCount(0);
    expect(existsSync(join(second,'.git'))).toBe(true);
    expect(existsSync(join(second,'.atlas','.git'))).toBe(false);
    expect(git('show-ref')).toBe(refs);
    expect(git('status','--porcelain','--','.atlas')).toBe('');
  } finally {
    for (const path of projects) await request.post(path + '/delete', {data:{}});
    rmSync(root, {recursive:true, force:true});
  }
});
