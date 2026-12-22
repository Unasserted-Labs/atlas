import { test, expect } from '@playwright/test';
import { mkdtempSync, rmSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';

test('external checkpoint, focused evidence repair, graph and reversible comparison', async ({page,request}) => {
  const root = mkdtempSync(join(tmpdir(),'atlas-repair-'));
  const button = (name:string) => page.getByRole('button',{name,exact:true});
  const created = await request.post('/api/projects',{data:{name:'Relay',root}});
  expect(created.ok()).toBeTruthy();
  const url = '/api/projects/' + (await created.json()).project.id;
  try {
    writeFileSync(join(root,'Current.cs'),'// local fixture');
    await page.clock.install();
    await page.goto('/');
    await button('Relay').click();
    await expect(button('Add lesson')).toBeVisible();
    const first = await request.post(url+'/checkpoint',{data:{
      expectedHead:'empty',retryKey:'initial',summary:'Record retrieval behavior',
      changes:[{specialist:'Retrieval',kind:'decision',text:'Preserve search terms.',sources:['Old.cs'],basis:'Fixture evidence'}]
    }});
    expect(first.ok()).toBeTruthy();
    const pin = (await first.json()).head;
    await page.clock.fastForward(16000);
    const toast = page.getByRole('status').filter({hasText:'Project knowledge changed'});
    await toast.getByRole('button',{name:'Timeline'}).click();
    await expect(page.getByRole('article')).toContainText('Record retrieval behavior');
    await button('Explorer').click();
    await button('Missing · Repair link').click();
    await page.getByLabel('Replacement file').fill('../outside.cs');
    await button('Update link').click();
    await expect(page.getByRole('alert')).toContainText('inside this project');
    await page.getByLabel('Replacement file').fill('Current.cs');
    await button('Update link').click();
    await expect(page.getByRole('article')).toContainText('Current.cs');
    await expect(page.getByRole('article')).toContainText('Fixture evidence');
    const original = await request.post(url+'/read',{data:{pin}});
    expect((await original.json()).records[0].sources).toEqual(['Old.cs']);
    await button('Graph').click();
    await page.getByLabel('Graph depth').selectOption('1');
    await button('Zoom in').click();
    await expect(page.getByText('125%',{exact:false}).last()).toBeVisible();
    await button('Retrieval').click();
    await button('Preserve search terms.').click();
    await button('Open lesson').click();
    await expect(page.getByRole('article')).toContainText('Current.cs');
    await button('Compare versions').click();
    await expect(page.locator('del')).toContainText(['Old.cs']);
    await expect(page.locator('ins')).toContainText(['Current.cs']);
    await button('Unified').click();
    await button('Swap checkpoints').click();
    await expect(page.locator('del')).toContainText(['Current.cs']);
    await expect(page.locator('ins')).toContainText(['Old.cs']);
    await button('Timeline').click();
    await page.getByLabel('Filter checkpoints').fill('retrieval behavior');
    await expect(page.getByRole('article')).toHaveCount(1);
    await page.keyboard.press('Control+k');
    await expect(page.getByLabel('Search expertise')).toBeFocused();
    await page.keyboard.type('terms');
    await page.keyboard.press('Enter');
    await expect(page.getByRole('article')).toContainText('Preserve search terms.');
  } finally {
    await request.post(url+'/delete',{data:{}});
    rmSync(root,{recursive:true,force:true});
  }
});
