import { expect } from '@playwright/test';
import { execFileSync } from 'node:child_process';
import { existsSync, mkdtempSync, readFileSync, writeFileSync, rmSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { test, initialize } from './folder';

test('folder specialists, conditional advice and evidence survive an ordinary record edit', async ({page}) => {
  const root = mkdtempSync(join(tmpdir(), 'atlas-guidance-'));
  const button = (name: string) => page.getByRole('button', {name, exact:true});
  const dialog = page.getByRole('dialog');
  const entry = join(root,'.atlas','records','layout.md');
  try {
    await initialize(page, root);
    await button('Specialists').click();
    await button('New specialist').click();
    for (const [name,value] of Object.entries({Name:'Events', 'Specialist ID':'venue', Description:'Room preparation',
      'Aliases, one per line':'Bookings', 'Paths, one per line':'venue/rooms.md'}))
      await dialog.getByLabel(name, {exact:true}).fill(value);
    await dialog.getByText('Release compatibility').click();
    await dialog.getByLabel('Source URL').fill('https://example.org/venue');
    await dialog.getByLabel('Compatible releases, one per line').fill('east\nwest');
    await button('Save specialist').click();
    await expect(page.getByRole('article')).toContainText('Bookings');
    await button('Edit Events').click();
    await dialog.getByLabel('Description').fill('Event preparation');
    await button('Save specialist').click();
    await expect(page.getByRole('article')).toContainText('Event preparation');
    await expect(page.getByRole('article')).toContainText('https://example.org/venue');
    await expect(page.getByRole('article')).toContainText('east, west');
    await button('Records').click();
    await button('New record').click();
    await dialog.getByText('Specialists and conditions').click();
    await dialog.getByText('Source reference').click();
    await dialog.getByRole('checkbox', {name:/Events/}).check();
    for (const [name,value] of Object.entries({'Record ID':'layout', Title:'Room capacity', Scope:'Events',
      'Reason and limits':'Allow forty seats.', Evidence:'Floor plan\nSection 2', 'Required facts (JSON)':'{"layout":["classroom"]}',
      'Applies when':'Indoors', Limitations:'Excludes stage area', 'How to verify':'Check floor plan',
      'Sources, one per line':'venue/rooms.md\nseats.md','Source origin':'Venue handbook'}))
      await dialog.getByLabel(name, {exact:true}).fill(value);
    await button('Save record').click();
    const article = page.getByRole('article');
    await expect(article).toContainText('Check floor plan');
    // A file-only author can supply provenance the editor doesn't create.
    const extra = {author:'Coordinator', created:'2026-02-02T12:00:00Z', dirty:false};
    const [start, metadata, body] = readFileSync(entry,'utf8').split('---');
    const original = {...JSON.parse(metadata), ...extra};
    writeFileSync(entry, start + '---\n' + JSON.stringify(original) + '\n---' + body);
    await button('Refresh').click();
    await expect(article).toContainText('Coordinator');
    await button('Edit record').click();
    await dialog.getByLabel('Title').fill('Indoor capacity');
    await button('Save record').click();
    await expect(article).toContainText('Indoor capacity');
    expect(JSON.parse(readFileSync(entry,'utf8').split('---')[1])).toEqual({...original,title:'Indoor capacity'});
    await button('Consult').click();
    await page.getByLabel('Task').fill('capacity');
    const result = page.getByRole('region',{name:'Consultation results'});
    await page.getByRole('combobox',{name:'Specialist',exact:true}).selectOption('venue');
    await button('Get guidance').click();
    await expect(result).toContainText('layout');
    await expect(result).not.toContainText('Allow forty seats.');
    await page.getByLabel('Known facts, one per line').fill('layout=classroom');
    await button('Get guidance').click();
    await expect(result).toContainText('Allow forty seats.');
    await expect(result).toContainText('Excludes stage area');
    await page.getByLabel('Known facts, one per line').fill('layout=theater');
    await button('Get guidance').click();
    await expect(result).toContainText('No matching guidance');
  } finally {
    rmSync(root, {recursive:true,force:true});
  }
});

test('portable dependencies pin, update and remove a Git revision', async ({page, request}) => {
  const root = mkdtempSync(join(tmpdir(), 'atlas-receiver-'));
  const source = mkdtempSync(join(tmpdir(), 'atlas-donor-'));
  const button = (name: string) => page.getByRole('button', {name, exact:true});
  const dialog = page.getByRole('dialog');
  const git = (...args:string[]) => execFileSync('git',['-C',source,...args],{encoding:'utf8'}).trim();
  try {
    await initialize(page, root);
    const result = await request.post('/api/folders', {data:{root:source, initialize:true}});
    expect(result.ok()).toBeTruthy();
    const folder = (await result.json()).folder;
    expect((await request.post('/api/folders/' + folder.id + '/specialist', {data:{specialist:{
      id:'layout', name:'Layout', description:'', aliases:[], paths:[],
      source:'https://example.org/shell', compatibleWith:['2.1'],
    }}})).ok()).toBeTruthy();
    const store = join(source,'.atlas');
    const publish = (choice:string) => {
      writeFileSync(join(store,'records','tray.md'), '---\n' + JSON.stringify({schema:1, id:'tray',
        kind:'decision', scope:'Tray', title:'Tray layout', evidence:'Measurements', origin:'fixture', specialists:['layout']}) +
        '\n---\n\n' + choice + '\n');
      git('add','.atlas');
      git('-c','user.name=Fixture','-c','user.email=fixture@example.org','commit','-qm',choice);
      return git('rev-parse','HEAD');
    };
    const first = publish('Show icons.');
    const second = publish('Show labels.');
    await button('Specialists').click();
    await button('Pin dependency').click();
    await dialog.getByLabel('Alias').fill('shell');
    await dialog.getByLabel('Specialist ID').fill('layout');
    await dialog.getByLabel('Target release').fill('2.0');
    await dialog.getByLabel('Source folder').fill(source);
    await dialog.getByLabel('Git revision').fill(first);
    await dialog.getByRole('button',{name:'Pin dependency'}).click();
    await expect(dialog.getByRole('alert')).toContainText('target');
    await dialog.getByLabel('Target release').fill('2.1');
    async function save(pin: string, label:string) {
      await dialog.getByLabel('Source folder').fill(source);
      await dialog.getByLabel('Git revision').fill(pin);
      await dialog.getByRole('button',{name:label}).click();
      await expect(page.getByRole('article')).toContainText(pin);
      await expect(page.getByRole('article')).toContainText('https://example.org/shell');
      await expect(page.getByRole('article')).toContainText('Target 2.1');
    }
    await save(first,'Pin dependency');
    await button('Consult').click();
    await page.getByRole('combobox', {name:'Specialist', exact:true}).selectOption({label:'shell · Layout'});
    await page.getByLabel('Task').fill('tray');
    await button('Get guidance').click();
    const resultPanel = page.getByRole('region',{name:'Consultation results'});
    await expect(resultPanel).toContainText('shell@' + first + '#tray');
    await expect(resultPanel).toContainText('Show icons.');
    await expect(page.getByText(/Pinned versions/)).toContainText('shell.version=2.1');
    await page.getByLabel('Known facts, one per line').fill('shell.version=2.0');
    await button('Get guidance').click();
    await expect(resultPanel).toContainText('target-mismatch');
    await expect(resultPanel).not.toContainText('Show icons.');
    await button('Specialists').click();
    // Another tab updating the pin must invalidate a pending removal.
    const other = await page.context().newPage();
    await other.goto('/');
    await other.getByRole('button',{name:'Specialists',exact:true}).click();
    await other.getByRole('button',{name:'Remove shell'}).click();
    await button('Update shell').click();
    await expect(dialog.getByLabel('Target release')).toHaveValue('2.1');
    await expect(dialog.getByLabel('Specialist ID')).not.toBeEditable();
    await save(second, 'Update dependency');
    await other.getByRole('button',{name:'Remove dependency'}).click();
    await expect(other.getByRole('dialog').getByRole('alert')).toContainText('Dependency changed');
    await other.getByRole('button',{name:'Cancel'}).click();
    await other.getByRole('button',{name:'Consult',exact:true}).click();
    await other.getByLabel('Task').fill('tray');
    const consult = other.getByRole('button',{name:'Get guidance'});
    await consult.click();
    const response = other.getByRole('region',{name:'Consultation results'});
    await expect(response).toContainText('Show labels.');
    await button('Remove shell').click();
    await button('Remove dependency').click();
    await expect(dialog).toHaveCount(0);
    await expect(button('Update shell')).toHaveCount(0);
    await consult.click();
    await expect(response).toContainText('No matching guidance');
    await other.close();
    expect(existsSync(join(root,'.atlas','dependencies','shell.md'))).toBe(false);
    expect(git('rev-parse','HEAD')).toBe(second);
  } finally {
    rmSync(root, {recursive:true,force:true});
    rmSync(source, {recursive:true,force:true});
  }
});
