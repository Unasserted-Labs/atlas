import { expect } from '@playwright/test';
import { test, openTools } from './folder';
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
    await openTools(page, root);
    await expect(button('Add lesson')).toBeVisible();
    const scope = {decision:'search.terms',outcome:'keep',when:{mode:['strict']},origin:'Retrieval fixture'};
    const first = await request.post(url+'/checkpoint',{data:{
      expectedHead:'empty',retryKey:'initial',summary:'Record retrieval behavior',
      changes:[{specialist:'Retrieval',kind:'decision',text:'Preserve search terms.',sources:['Old.cs'],basis:'Fixture evidence',...scope}]
    }});
    expect(first.ok()).toBeTruthy();
    const pin = (await first.json()).head;
    await page.clock.fastForward(16000);
    const toast = page.getByRole('status').filter({hasText:'Project knowledge changed'});
    await toast.screenshot({path:'test-results/atlas/compact.png'});
    await toast.getByRole('button',{name:'Checkpoints'}).click();
    await expect(page.getByRole('article')).toContainText('Record retrieval behavior');
    await expect(page.getByText(/Retrieval .*Preserve search terms\./)).toBeVisible();
    await page.screenshot({path:'test-results/atlas/timeline.png'});
    await button('Explorer').click();
    await button('Missing · Repair link').click();
    await page.getByLabel('Replacement file').fill('../outside.cs');
    await button('Update link').click();
    await expect(page.getByRole('alert')).toContainText('inside this project');
    await page.getByLabel('Replacement file').fill('Current.cs');
    await button('Update link').click();
    await expect(page.getByRole('dialog')).toHaveCount(0);
    await expect(page.getByRole('article')).toContainText('Current.cs');
    await expect(page.getByRole('article')).toContainText('Fixture evidence');
    const repaired = await request.post(url+'/read',{data:{pin:'latest'}});
    expect((await repaired.json()).records[0]).toMatchObject({...scope,sources:['Current.cs']});
    const original = await request.post(url+'/read',{data:{pin}});
    expect((await original.json()).records[0].sources).toEqual(['Old.cs']);
    await page.screenshot({path:'test-results/atlas/explorer.png'});
    await button('Graph').click();
    await page.getByLabel('Graph depth').selectOption('1');
    await page.screenshot({path:'test-results/atlas/graph.png'});
    await button('Zoom in').click();
    await expect(page.locator('.graph')).toContainText('125%');
    const graph = page.getByLabel('Specialists and lessons');
    await graph.getByRole('button',{name:'Retrieval'}).press('Enter');
    await graph.getByRole('button',{name:'Preserve search terms.'}).press('Enter');
    await button('Open lesson').click();
    await expect(page.getByRole('article')).toContainText('Current.cs');
    await button('Compare versions').click();
    await expect(page.locator('del')).toContainText(['Old.cs']);
    await expect(page.locator('ins')).toContainText(['Current.cs']);
    await page.screenshot({path:'test-results/atlas/compare.png'});
    await button('Unified').click();
    await button('Swap checkpoints').click();
    await expect(page.locator('del')).toContainText(['Current.cs']);
    await expect(page.locator('ins')).toContainText(['Old.cs']);
    await button('Checkpoints').click();
    await page.getByLabel('Filter checkpoints').fill('retrieval behavior');
    await expect(page.getByRole('article')).toHaveCount(1);
    const directory = page.getByLabel('Specialist directory');
    await directory.getByRole('button', {name: /Retrieval/}).click();
    await page.keyboard.press('Control+k');
    await expect(page.getByLabel('Search expertise')).toBeFocused();
    await page.keyboard.type('terms');
    const filtered = page.waitForRequest(r => r.url().endsWith('/find') && r.postDataJSON()?.query === 'terms');
    await page.keyboard.press('Enter');
    expect((await filtered).postDataJSON().specialist).toBe('Retrieval');
    await expect(page.getByRole('article')).toContainText('Preserve search terms.');
    await button('All lessons').click();
    await expect(page.getByLabel('Search expertise')).toHaveValue('terms');
  } finally {
    await request.post(url+'/delete',{data:{}});
    rmSync(root,{recursive:true,force:true});
  }
});

test('focused FRAME document receives one repair and returns the saved result to Explorer', async ({page,context,request}) => {
  const root = mkdtempSync(join(tmpdir(),'atlas-window-'));
  const created = await request.post('/api/projects',{data:{name:'Relay',root}});
  expect(created.ok()).toBeTruthy();
  const url = '/api/projects/' + (await created.json()).project.id;
  try {
    const path = join(root,'Updated.cs');
    writeFileSync(path,'// fixture');
    const saved = await request.post(url+'/checkpoint',{data:{expectedHead:'empty',retryKey:'window',
      changes:[{specialist:'Storage',kind:'procedure',text:'Check the storage path.',sources:['Missing.cs']}]}});
    expect(saved.ok()).toBeTruthy();
    const calls:string[] = [];
    await context.exposeFunction('frameCall',(name:string) => {
      calls.push(name);
      return name === 'chooseFile' ? path : name === 'focusTask' ? 'fixture' : 'ok';
    });
    await context.addInitScript(() => {
      const host = window as Window & {frameCall?: (name:string) => Promise<string>};
      Object.defineProperty(window,'frameDesktop',{value:{ready:true,call:host.frameCall}});
    });
    await openTools(page, root);
    await page.getByRole('button',{name:'Missing · Repair link'}).click();
    await expect.poll(() => calls.includes('focusTask')).toBeTruthy();
    const focus = await context.newPage();
    await focus.setViewportSize({width:560,height:470});
    await focus.goto('/?focus=repair#fixture');
    await expect(focus.getByText('Missing.cs')).toBeVisible();
    await focus.getByRole('button',{name:'Browse'}).click();
    await expect(focus.getByLabel('Replacement file')).toHaveValue('Updated.cs');
    await focus.screenshot({path:'test-results/atlas/focused.png'});
    await focus.getByRole('button',{name:'Update link'}).click();
    await expect.poll(() => calls.includes('closeTask')).toBeTruthy();
    await expect(page.getByRole('article')).toContainText('Updated.cs');
    await page.setViewportSize({width:800,height:560});
    await page.getByLabel('Appearance').selectOption('dark');
    for (const name of ['Explorer','Graph','Checkpoints','Compare']) {
      await page.getByRole('button',{name,exact:true}).click();
      await expect(page.locator('main h1').first()).toBeVisible();
      expect(await page.evaluate(() => document.body.scrollWidth)).toBeLessThanOrEqual(800);
    }
  } finally {
    await request.post(url+'/delete',{data:{}});
    rmSync(root,{recursive:true,force:true});
  }
});
