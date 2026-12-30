import { expect, test as base, type Page } from '@playwright/test';

// The API process runs for the whole suite. Keep each test's shortcuts local to it.
export const test = base.extend<{bookmarks: void}>({
  bookmarks: [async ({request}, use) => {
    const list = async () => (await (await request.get('/api/folders')).json()).folders as {id:string}[];
    const originals = new Set((await list()).map(f => f.id));
    await use();
    for (const folder of await list()) if (!originals.has(folder.id))
      await request.post('/api/folders/' + folder.id + '/remove', {data: {}});
  }, {auto: true}],
});

export async function initialize(page: Page, root: string) {
  await page.goto('/');
  await page.getByLabel('Folder path').fill(root);
  await page.getByRole('button', {name: 'Open folder', exact: true}).click();
  await page.getByRole('button', {name: 'Initialize .atlas'}).click();
  await expect(page.getByRole('button', {name:'Switch folder'})).toHaveAttribute('title', root);
}

export async function openTools(page: Page, root: string) {
  const result = await page.request.post('/api/folders', {data:{root, initialize:true}});
  expect(result.ok(), await result.text()).toBeTruthy();
  await page.goto('/');
  const current = page.getByRole('button', {name:'Switch folder'});
  if (await current.getAttribute('title') !== root) {
    await current.click();
    await page.getByRole('navigation', {name:'Folders'}).getByRole('button').filter({hasText:root}).click();
  }
  await expect(current).toHaveAttribute('title', root);
  await page.getByRole('button', {name:'Agent tools'}).click();
}
