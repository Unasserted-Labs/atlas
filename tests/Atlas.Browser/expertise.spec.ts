import { test, expect } from '@playwright/test';

test('create, specialize, correct and reopen an independent historical chat', async ({ page }) => {
  await page.goto('/');
  const button = (name: string) => page.getByRole('button', { name, exact: true });
  await button('Research library').click();
  await button('Specialists').click();
  async function add(name: string, text: string, parent?: string) {
    await button('Add knowledge').click();
    await page.getByLabel('Specialist name').fill(name);
    await page.getByLabel('Lesson', { exact: true }).fill(text);
    await page.getByLabel('Source or setup').fill('Controlled example');
    if (parent) await page.getByLabel('Inherit for a new specialist').selectOption({label: parent});
    await button('Save lesson').click();
    await expect(page.getByRole('heading', { name, exact: true })).toBeVisible();
    await expect(page.locator("main").getByText(text, {exact:true})).toBeVisible();
  }
  await add('Retail operations', 'Our shops use regional stock tables.');
  await add('Inventory audits', 'Count stock every six weeks.', 'Retail operations · v1');
  await expect(button('Pinned parent · Retail operations v1')).toBeVisible();
  await page.getByText('Correct this record').click();
  await page.getByLabel('Correction', {exact:true}).fill('Count stock every two weeks.');
  await button('Save correction').click();
  await expect(button('Chat with v2')).toBeVisible();
  await page.getByLabel('Implementation task').fill('Prepare an inventory audit');
  await button('Prepare context').click();
  await expect(page.locator('pre:visible')).toContainText('two weeks');
  await expect(page.locator('pre:visible')).toContainText('regional stock');
  await expect(page.locator('pre:visible')).not.toContainText('six weeks');
  await page.getByLabel('Revision', {exact:true}).selectOption({label:'v1'});
  await button('Chat with v1').click();
  await page.getByLabel('Message Atlas').fill('How frequently should we count stock?');
  await button('Send message').click();
  await expect(page.locator('.sp-meta')).toContainText('ask · completed');
  await expect(page.locator('.sp-answer')).toContainText('six weeks');
  await expect(page.locator('.sp-answer')).not.toContainText('two weeks');
  await button('Pinned · Inventory audits · v1').click();
  await button('Latest · v2').click();
  await page.getByText('Organize specialist').click();
  await page.getByLabel('Display name').fill('Stock auditing');
  await button('Save organization').click();
  await expect(page.getByRole('heading', {name: 'Stock auditing'})).toBeVisible();
  await expect(button('Chat with v2')).toBeVisible();
});
