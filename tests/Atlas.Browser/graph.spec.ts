import { expect } from '@playwright/test';
import { mkdirSync, mkdtempSync, rmSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { initialize, test } from './folder';

test('graph follows the current page and returns to the selected accepted record with filters intact', async ({page}) => {
  const root = mkdtempSync(join(tmpdir(), 'atlas-graph-'));
  const button = (name: string) => page.getByRole('button', {name, exact:true});
  const graph = page.getByLabel('Specialists and records');
  try {
    await initialize(page, root);
    const topics = join(root,'.atlas','specialists');
    mkdirSync(topics, {recursive:true});
    for (const topic of [{id:'events',name:'Events'}, {id:'rooms',name:'Rooms',parentId:'events'}, {id:'safety',name:'Safety'}])
      writeFileSync(join(topics,topic.id+'.json'), JSON.stringify({...topic, description:'', aliases:[], paths:[]}));
    for (let i=0; i<53; i++) {
      const id = 'r' + String(i).padStart(2,'0');
      const lesson = {schema:1, id, title:'Capacity '+i, scope:'Venues', kind:'fact',
        evidence:'Seating plan '+i, origin:'fixture', status:i === 52 ? 'proposed' : 'accepted',
        specialists:i === 51 ? ['rooms','safety'] : ['rooms']};
      writeFileSync(join(root,'.atlas','records',id+'.md'), '---\n' + JSON.stringify(lesson) + '\n---\n\nLimit '+i+' seats.\n');
    }
    await page.getByLabel('Search records').fill('capacity');
    await button('Search').click();
    await button('Next').click();
    await expect(page.getByRole('article')).toContainText('Capacity 50');
    await button('Graph').click();
    await expect(page.getByText(/filtered results · Page 2 of 2/)).toBeVisible();
    await expect(graph.getByRole('button',{name:'Events'})).toBeVisible();
    await expect(page.getByLabel('Center graph on').getByRole('option')).toHaveCount(5);
    await page.getByLabel('Graph depth').selectOption('1');
    await expect(graph.getByRole('button',{name:'Events'})).toHaveCount(0);
    await graph.getByRole('button',{name:'Rooms'}).press('Enter');
    await graph.getByRole('button',{name:'Capacity 51'}).press('Enter');
    await expect(graph.getByRole('button',{name:'Safety'})).toBeVisible();
    await expect(page.getByRole('complementary')).toContainText('Seating plan 51');
    await page.screenshot({path:'test-results/atlas/graph.png'});
    await button('Zoom in').click();
    await expect(page.locator('.graph')).toContainText('125%');
    await button('Open record').click();
    await expect(page.getByRole('article')).toContainText('Capacity 51');
    await expect(page.getByLabel('Search records')).toHaveValue('capacity');
    await expect(page.getByText('Page 2')).toBeVisible();
    await page.setViewportSize({width:800,height:560});
    await page.getByLabel('Appearance').selectOption('dark');
    for (const name of ['Records','Graph','Timeline','Specialists','Consult']) {
      await button(name).click();
      await expect(page.locator('main h1').first()).toBeVisible();
      expect(await page.evaluate(() => document.body.scrollWidth)).toBeLessThanOrEqual(800);
    }
  } finally {
    rmSync(root, {recursive:true,force:true});
  }
});

test('a dense ring of specialists remains distinct from the records linked to it', async ({page}) => {
  const root = mkdtempSync(join(tmpdir(), 'atlas-rings-'));
  try {
    await initialize(page, root);
    const topics = join(root,'.atlas','specialists');
    mkdirSync(topics, {recursive:true});
    await page.setViewportSize({width:1320,height:900});
    const save = (id:string, parentId?:string) => writeFileSync(join(topics,id+'.json'),
      JSON.stringify({id,name:id,parentId,description:'',aliases:[],paths:[]}));
    save('venues');
    for (let i=0; i<50; i++) {
      const id = 'record-' + i;
      save('room-' + i, 'venues');
      const lesson = {schema:1,id,title:'Seating '+i,scope:'Venues',kind:'fact',
        evidence:'Plan '+i,origin:'fixture',status:'accepted',specialists:['room-'+i]};
      writeFileSync(join(root,'.atlas','records',id+'.md'), '---\n'+JSON.stringify(lesson)+'\n---\n\nTable '+i+'\n');
    }
    await page.reload();
    await page.getByRole('button',{name:'Graph',exact:true}).click();
    await page.getByLabel('Center graph on').selectOption('specialist/venues');
    const points = page.getByLabel('Specialists and records').getByRole('button');
    await expect(points).toHaveCount(101);
    const positions = await points.evaluateAll(nodes => nodes.map(node => node.getAttribute('transform')));
    expect(new Set(positions).size).toBe(101);
    await expect(page.getByRole('button',{name:'Fit graph'})).toBeInViewport();
    const inspector = page.getByRole('complementary');
    expect(await inspector.evaluate(el => el.scrollHeight > el.clientHeight)).toBe(true);
    await inspector.getByRole('button').last().scrollIntoViewIfNeeded();
    await expect(points.first()).toBeInViewport();
  } finally {
    rmSync(root, {recursive:true,force:true});
  }
});
