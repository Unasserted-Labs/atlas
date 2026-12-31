import { expect } from '@playwright/test';
import { test } from './folder';

test('earlier private checkpoints offer a preview without migrating or opening automatically', async ({page}) => {
  await page.route('**/api/migrations', route => route.fulfill({json:{
    projects:[{name:'Old project', root:'/fixtures/demo', source:'/fixtures/old/expertise.git'}],
  }}));
  const writes: string[] = [];
  page.on('request', req => {
    if (req.method() !== 'GET') writes.push(req.url());
  });
  await page.goto('/');
  await page.getByRole('button', {name:'Review migration'}).click();
  const dialog = page.getByRole('dialog');
  await expect(dialog).toContainText('Old project');
  await expect(dialog).toContainText('/fixtures/old/expertise.git');
  await expect(dialog).toContainText('Atlas migrate --from');
  await expect(dialog).toContainText('--apply');
  await page.keyboard.press('Escape');
  await expect(page.getByRole('heading',{name:'Open an ATLAS folder'})).toBeVisible();
  expect(writes).toEqual([]);
});
