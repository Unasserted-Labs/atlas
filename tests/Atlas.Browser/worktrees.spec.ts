import { execFileSync } from 'node:child_process';
import { expect } from '@playwright/test';
import { existsSync, mkdirSync, mkdtempSync, readFileSync, rmSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { test, initialize } from './folder';

test('switching worktrees reads each checkout and leaves branches, refs and staged changes alone', async ({page}) => {
  const root = mkdtempSync(join(tmpdir(), 'atlas-worktree-ui-'));
  const first = join(root, 'original');
  const second = join(root, 'detached');
  const button = (name:string) => page.getByRole('button', {name,exact:true});
  const article = page.getByRole('article');
  const git = (...args:string[]) => execFileSync('git', ['-C',first,...args], {encoding:'utf8'}).trim();
  try {
    mkdirSync(first);
    await initialize(page, first);
    const record = join('.atlas', 'records', 'limit.md');
    const proposal = '---\n' + JSON.stringify({
      schema:1, id:'limit', kind:'decision', scope:'Import', title:'Batch size',
      origin:'fixture', status:'proposed', evidence:'Test import',
    }) + '\n---\n\nUse small batches.\n';
    writeFileSync(join(first, record), proposal);
    git('add','.atlas');
    git('-c','user.name=Fixture','-c','user.email=fixture@example.org','commit','-qm','Propose a limit');
    git('worktree','add','--quiet','--detach',second,'HEAD');
    writeFileSync(join(first,'staged.txt'), 'Keep staged');
    git('add','staged.txt');
    const refs = git('show-ref');
    const index = git('ls-files','--stage');
    await button('Open folder').click();
    await page.getByLabel('Folder path').fill(second);
    await page.getByRole('dialog').getByRole('button', {name:'Open folder',exact:true}).click();
    await expect(button('Switch folder')).toHaveAttribute('title', second);
    await expect(article).toContainText('Use small batches.');
    await button('Edit proposal').click();
    await page.getByLabel('Reason and limits').fill('Limit each batch to ten rows.');
    await button('Save proposal').click();
    await expect(article).toContainText('Limit each batch to ten rows.');
    await page.reload();
    await expect(button('Switch folder')).toHaveAttribute('title', second);
    await button('Switch folder').click();
    await button('original').click();
    await expect(article).toContainText('Use small batches.');
    expect(readFileSync(join(first, record),'utf8')).toBe(proposal);
    expect(readFileSync(join(second, record),'utf8')).toContain('Limit each batch to ten rows.');
    expect(existsSync(join(second,'.atlas','.git'))).toBe(false);
    expect(git('show-ref')).toBe(refs);
    expect(git('ls-files','--stage')).toBe(index);
  } finally {
    rmSync(root, {recursive:true, force:true});
  }
});
