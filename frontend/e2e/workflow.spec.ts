import { expect, test, type Browser, type Page } from '@playwright/test';

const username = process.env.SOULE2E_USERNAME ?? 'Alens227';
const password = process.env.SOULE2E_PASSWORD;
const base = process.env.SOULE2E_API ?? 'http://localhost:5000';
const baseURL = process.env.SOULE2E_FRONTEND ?? 'http://localhost:4200';

function credentials() {
  if (!password || process.env.SOULE2E_ISOLATED !== '1') throw new Error('Set SOULE2E_PASSWORD and SOULE2E_ISOLATED=1 for an isolated QA deployment.');
  return { username, password };
}

async function adminLogin(browser: Browser) {
  const ctx = await browser.newContext({baseURL});
  const page = await ctx.newPage();
  await page.goto('/admin/login');
  await page.getByLabel('Username').fill(credentials().username);
  await page.getByLabel('Password').fill(credentials().password);
  await page.getByRole('button', { name: 'Sign in' }).click();
  await expect(page.getByRole('heading', { name: 'Dashboard', exact: true })).toBeVisible();
  return { ctx, page };
}

async function invitation(admin: Page, name: string, count = 15) {
  await admin.goto('/admin/challenges/create');
  await admin.getByLabel('Participant display name').fill(name);
  await admin.getByLabel('Question count').fill(String(count));
  await admin.getByRole('button', { name: 'Create invitation' }).click();
  await expect(admin.getByRole('img', { name: /QR code/ })).toBeVisible();
  return admin.getByRole('textbox', { name: 'Invitation link' }).inputValue();
}

async function consent(participant: Page, link: string, live: boolean) {
  await participant.goto(link);
  await expect(participant.getByRole('heading', { name: 'Welcome to Soul Challenge' })).toBeVisible();
  await expect(participant).toHaveURL(/\/challenge$/);
  await participant.getByText('I am 18 years of age or older.').click();
  await participant.getByText('I freely consent to participate.').click();
  await participant.getByText('I consent to administrator access to my submitted answers.').click();
  const ai = participant.getByRole('checkbox', { name: /Allow external AI processing/ });
  await expect(ai).not.toBeChecked();
  const liveBox = participant.getByRole('checkbox', { name: /Share confirmed answers live/ });
  await expect(liveBox).not.toBeChecked();
  if (live) await liveBox.check();
  await participant.getByRole('button', { name: 'Continue' }).click();
  await expect(participant.getByRole('heading', { name: 'Ready to reflect?' })).toBeVisible();
  await participant.getByRole('button', { name: 'Start challenge' }).click();
  await expect(participant.getByRole('timer')).toBeVisible();
}

async function answer(page: Page) {
  const radio = page.getByRole('radio').first();
  const checkbox = page.locator('.choices').getByRole('checkbox').first();
  if (await radio.count()) await radio.check();
  else if (await checkbox.count()) await checkbox.check();
  else await expect(page.getByRole('button', { name: /^Move .* down$/ }).first()).toBeVisible();
  await page.getByRole('button', { name: 'Next', exact: true }).click();
}

test('independent administrator and participant complete 15 questions, review, PDF, reveal and expiry', async ({ browser }) => {
  const { ctx, page: admin } = await adminLogin(browser);
  const link = await invitation(admin, 'Browser QA ' + Date.now());
  await admin.getByRole('link', { name: 'Open live dashboard' }).click();
  const participantContext = await browser.newContext({baseURL});
  const participant = await participantContext.newPage();
  try {
    await consent(participant, link, true);
    await expect(admin.getByText('Online', { exact: true })).toBeVisible();
    await expect(participant.getByText('Live connection', { exact: true })).toBeVisible();
    await expect(admin.getByText('Live updates', { exact: true })).toBeVisible();
    const initialId = await participant.locator('[data-question-id]').getAttribute('data-question-id');
    await participant.reload();
    await expect(participant.locator('[data-question-id]')).toHaveAttribute('data-question-id', initialId!);
    for (let i = 1; i <= 15; i++) {
      await expect(participant.locator('.question-progress')).toContainText('Question ' + i + ' of 15');
      await answer(participant);
      if (i === 1) await expect(admin.getByText(/Answered$/).filter({ hasText: /^1 · .* · Answered$/ })).toBeVisible();
    }
    await participant.getByRole('button', { name: 'Submit Soul Challenge' }).click();
    await expect(participant.getByRole('heading', { name: /SOUL CHALLENGE\s*COMPLETED/ })).toBeVisible();
    await admin.getByRole('link', { name: 'Open report' }).click();
    await expect(admin.getByRole('heading', { name: 'Report overview' })).toBeVisible();
    await admin.getByLabel('Private review note').fill('Synthetic confidential review note.');
    await admin.getByRole('button', { name: 'Save note' }).click();
    await expect(admin.getByText('Review note saved.')).toBeVisible();
    const download = admin.waitForEvent('download');
    await admin.getByRole('button', { name: 'Download PDF' }).click();
    await expect((await download).suggestedFilename()).toMatch(/\.pdf$/);
    await admin.getByRole('button', { name: 'Approve participant summary' }).click();
    await expect(admin.locator('.badge').filter({hasText: /^Approved For Reveal$/})).toBeVisible();
    await admin.getByRole('button', { name: 'Reveal results' }).click();
    await admin.getByRole('button', { name: '15s', exact: true }).click();
    await admin.getByRole('button', { name: 'Confirm reveal' }).click();
    await expect(participant.getByRole('heading', { name: 'Your reflection results' })).toBeVisible();
    await expect(participant.getByText('Synthetic confidential review note.')).toHaveCount(0);
    await expect(participant.getByRole('heading', { name: /SOUL CHALLENGE\s*COMPLETED/ })).toBeVisible({timeout: 23000});
    const token = await participant.evaluate(() => sessionStorage.getItem('soul.participant'));
    expect((await participant.request.get(base + '/api/v1/participant/results', {headers: { Authorization: 'Bearer ' + token }})).status()).toBe(403);
    await admin.getByRole('button', { name: 'Reveal results' }).click();
    await admin.getByRole('button', { name: '30s', exact: true }).click();
    await admin.getByRole('button', { name: 'Confirm reveal' }).click();
    await expect(participant.getByRole('heading', { name: 'Your reflection results' })).toBeVisible();
    await admin.getByRole('button', { name: 'Revoke result access' }).click();
    await expect(participant.getByRole('heading', { name: /SOUL CHALLENGE\s*COMPLETED/ })).toBeVisible();
    await participant.getByRole('button', { name: 'Request data deletion' }).click();
    await participant.getByRole('button', { name: 'Confirm deletion request' }).click();
    await expect(participant.getByText('Your deletion request has been recorded.')).toBeVisible();
  } finally { await participantContext.close(); await ctx.close(); }
});

test('live sharing can be revoked and browser reconnection restores server state', async ({ browser }) => {
  const { ctx, page: admin } = await adminLogin(browser);
  const link = await invitation(admin, 'Browser privacy QA ' + Date.now(), 5);
  await admin.getByRole('link', { name: 'Open live dashboard' }).click();
  const participantContext = await browser.newContext({baseURL});
  const participant = await participantContext.newPage();
  try {
    await consent(participant, link, false);
    await expect(admin.getByText('Live answer sharing is disabled by the participant.')).toBeVisible();
    await participant.getByRole('button', { name: 'Sharing preferences' }).click();
    await participant.getByRole('checkbox', { name: 'Share confirmed answers live' }).check();
    await participant.getByRole('button', { name: 'Save preferences' }).click();
    await expect(admin.locator('.live-answer').first()).toBeVisible();
    await participant.getByRole('button', { name: 'Sharing preferences' }).click();
    await participant.getByRole('checkbox', { name: 'Share confirmed answers live' }).uncheck();
    await participant.getByRole('button', { name: 'Save preferences' }).click();
    await expect(admin.locator('.live-answer')).toHaveCount(0);
    const question = participant.locator('[data-question-id]');
    const id = await question.getAttribute('data-question-id');
    await participantContext.setOffline(true);
    await participant.getByRole('button', { name: 'Skip question' }).click();
    await expect(participant.getByRole('alert')).toContainText(/connect/i);
    await participantContext.setOffline(false);
    await expect(participant.getByText('Live connection', { exact: true })).toBeVisible({timeout: 12000});
    await expect(question).toHaveAttribute('data-question-id', id!);
    await participant.getByRole('button', { name: 'Skip question' }).click();
    await expect(participant.locator('.question-progress')).toContainText('Question 2 of 5');
  } finally { await participantContext.close(); await ctx.close(); }
});

test('public pages fit mobile and direct administrator navigation requires a session', async ({ page }) => {
  await page.setViewportSize({width: 390, height: 844});
  await page.goto('/');
  await expect(page.getByRole('heading', { name: 'Soul Challenge' })).toBeVisible();
  expect(await page.evaluate(() => document.documentElement.scrollWidth)).toBeLessThanOrEqual(390);
  await page.getByRole('link', { name: 'Explore the experience' }).click();
  await expect(page.getByRole('heading', { name: 'Reflection in three steps.' })).toBeVisible();
  await page.goto('/admin/dashboard');
  await expect(page).toHaveURL(/\/admin\/login/);
  await expect(page.getByRole('heading', { name: 'Welcome back.' })).toBeVisible();
});
