import { expect, test } from '@playwright/test';

test('scope learning, correct a record and reorganize without changing its old snapshot', async ({page, request}) => {
  const project = await (await request.post('/api/workspaces', {
    data: {name: 'Expertise fixture', seedExample: false}
  })).json();
  await page.goto('/');
  await page.getByLabel('Expertise scope').selectOption(project.id);
  await page.getByRole('button', {name: 'Settings', exact: true}).click();
  await page.getByRole('button', {name: 'Data', exact: true}).click();
  await expect(page.getByText(project.id, {exact:true})).toBeVisible();
  const policy = page.getByRole('checkbox', {name:/Allow routine reports/});
  await policy.check();
  await expect.poll(async () => (await (await request.get('/api/library?project=' + project.id)).json()).policy.routineReports).toBe(true);
  await page.getByRole('button', {name: 'Done', exact:true}).click();
  const input = page.getByRole('textbox', {name:'Message Atlas'});
  await input.fill('Could you look into computational matter simulation?');
  await input.press('Enter');
  await page.getByRole('button', {name:/Saved computational matter simulation · v1/}).click();
  await page.getByText('Correct this record').click();
  await page.getByLabel('Correction', {exact:true}).fill('Synthetic fixture correction for the local solver.');
  await page.getByRole('button', {name:'Save correction'}).click();
  await expect(page.getByRole('heading', {name:'Added in v2'})).toBeVisible();
  await page.getByText('Organize specialist').click();
  await page.getByLabel('Display name').fill('Local simulation fixture');
  await page.getByRole('button', {name:'Save organization'}).click();
  await expect(page.getByRole('heading', {name:'Local simulation fixture'})).toBeVisible();
  await page.getByLabel('Revision', {exact:true}).selectOption({label:'v1'});
  await expect(page.getByRole('heading', {name:'Added in v1'})).toBeVisible();
  await expect(page.getByText(/Saved as computational matter simulation/)).toBeVisible();
  await expect(page.locator('.sp-page')).not.toContainText('Synthetic fixture correction');
  await page.getByLabel('Expertise scope').selectOption('');
  expect((await (await request.get('/api/library')).json()).specialists.map((s: {name:string}) => s.name))
    .not.toContain('Local simulation fixture');
});
