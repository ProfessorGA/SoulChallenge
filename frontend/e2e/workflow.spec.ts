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

async function invitation(admin: Page, name: string, count = 15, bankVersion = '2.0.0') {
  await admin.goto('/admin/challenges/create');
  await admin.getByLabel('Participant display name').fill(name);
  await admin.getByLabel('Question bank').selectOption(bankVersion);
  if (bankVersion !== '3.0.0') await admin.getByLabel('Question count').fill(String(count));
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
  const none = page.locator('.choices').getByRole('checkbox', { name: 'None of these' });
  const substantive = page.locator('.choices').getByRole('checkbox', { name: /^(?!None of these$).+/ }).first();
  if (await radio.count()) await radio.check();
  else if (await none.count()) {
    await substantive.check();
    await none.check();
    await expect(page.locator('.choices').getByRole('checkbox', { checked: true })).toHaveCount(1);
    await substantive.check();
    await expect(none).not.toBeChecked();
  } else {
    const rank = page.locator('.ranking li');
    const label = await rank.nth(1).locator('span:not(.rank-grip)').textContent();
    await page.getByRole('button', { name: /^Move .* down$/ }).first().click();
    await expect(rank.first().locator('span:not(.rank-grip)')).toHaveText(label!);
    const grip = await rank.first().locator('.rank-grip').boundingBox();
    const target = await rank.nth(1).boundingBox();
    expect(grip && target).toBeTruthy();
    await page.mouse.move(grip!.x + grip!.width / 2, grip!.y + grip!.height / 2);
    await page.mouse.down();
    await page.mouse.move(grip!.x + grip!.width / 2, target!.y + target!.height / 2 + 8, { steps: 12 });
    await page.mouse.up();
    await expect(rank.nth(1).locator('span:not(.rank-grip)')).toHaveText(label!);
  }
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
    const formats: Record<string, number> = {};
    for (let i = 1; i <= 15; i++) {
      await expect(participant.locator('.question-progress')).toContainText('Question ' + i + ' of 15');
      const format = (await participant.locator('.question-meta .overline').textContent())!.trim();
      formats[format] = (formats[format] ?? 0) + 1;
      if (i === 15) expect(format).toBe('Reflection');
      await answer(participant);
      if (i === 1) await expect(admin.getByText(/Answered$/).filter({ hasText: /^1 · .* · Answered$/ })).toBeVisible();
    }
    expect(formats).toEqual({ 'Situational Judgement': 6, 'Single Choice': 3, 'Multiple Selection': 2, 'Yes No': 2, 'Priority Ranking': 1, Reflection: 1 });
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
    await participant.getByRole('button', { name: 'Prefer not to answer' }).click();
    await expect(participant.getByRole('alert')).toContainText(/connect/i);
    await participantContext.setOffline(false);
    await expect(participant.getByText('Live connection', { exact: true })).toBeVisible({timeout: 12000});
    await expect(question).toHaveAttribute('data-question-id', id!);
    await participant.getByRole('button', { name: 'Prefer not to answer' }).click();
    await expect(participant.locator('.question-progress')).toContainText('Question 2 of 5');
  } finally { await participantContext.close(); await ctx.close(); }
});

test('public pages fit mobile and direct administrator navigation requires a session', async ({ page }) => {
  await page.setViewportSize({width: 390, height: 844});
  await page.goto('/');
  await expect(page.getByRole('heading', { level: 1, name: 'Soul Challenge', exact: true })).toBeVisible();
  expect(await page.evaluate(() => document.documentElement.scrollWidth)).toBeLessThanOrEqual(390);
  await page.getByRole('link', { name: 'Explore the experience' }).click();
  await expect(page.getByRole('heading', { name: 'Reflection in three steps.' })).toBeVisible();
  await page.goto('/admin/dashboard');
  await expect(page).toHaveURL(/\/admin\/login/);
  await expect(page.getByRole('heading', { name: 'Welcome back.' })).toBeVisible();
});

test('a participant can enter their details on the homepage and begin answering without an invitation', async ({ page }) => {
  credentials();
  await page.setViewportSize({ width: 390, height: 844 });
  await page.goto('/');
  await page.getByRole('link', { name: 'Start the challenge', exact: true }).click();
  await expect(page.getByRole('heading', { name: 'Start your Soul Challenge' })).toBeVisible();
  await page.getByLabel('Display name').fill('Synthetic public participant');
  await page.getByLabel('Time per question').selectOption('Untimed');
  await page.getByRole('button', { name: 'Begin answering' }).click();
  await expect(page.getByRole('alert')).toContainText('confirm all three consent statements');
  await page.getByRole('checkbox', { name: 'I am 18 years of age or older.' }).check();
  await page.getByRole('checkbox', { name: 'I freely consent to participate.' }).check();
  await page.getByRole('checkbox', { name: 'I consent to administrator access to my submitted answers.' }).check();
  await page.getByRole('button', { name: 'Begin answering' }).click();
  await expect(page).toHaveURL(/\/challenge$/);
  await expect(page.locator('.question-progress')).toContainText('Question 1 of 30');
  await expect(page.getByText('Untimed', { exact: true })).toBeVisible();
  await answer(page);
  await expect(page.locator('.question-progress')).toContainText('Question 2 of 30');
  await page.reload();
  await expect(page.locator('.question-progress')).toContainText('Question 2 of 30');
  for (let position = 2; position <= 30; position++) {
    await expect(page.locator('.question-progress')).toContainText('Question ' + position + ' of 30');
    await page.getByRole('button', { name: 'Prefer not to answer' }).click();
  }
  await page.getByRole('button', { name: 'Submit Soul Challenge' }).click();
  await expect(page.getByRole('heading', { name: /SOUL CHALLENGE\s*COMPLETED/ })).toBeVisible();
  await expect(page.getByText('Your Soul Summary is ready and awaiting administrator approval.')).toBeVisible({ timeout: 15000 });
  await expect(page.getByRole('heading', { name: 'Your quick reflection' })).toHaveCount(0);
  await page.reload();
  await expect(page.getByText('Your Soul Summary is ready and awaiting administrator approval.')).toBeVisible();
});

test('V3 bilingual invitation, live preview, reviewed PDF, 60-second reveal and unchanged expiration', async ({ browser }) => {
  test.setTimeout(145_000);
  const { ctx, page: admin } = await adminLogin(browser);
  const link = await invitation(admin, 'V3 bilingual QA ' + Date.now(), 30, '3.0.0');
  await admin.getByRole('link', { name: 'Open live dashboard' }).click();
  const participantContext = await browser.newContext({ baseURL, viewport: { width: 420, height: 850 } });
  const participant = await participantContext.newPage();
  try {
    await consent(participant, link, true);
    await expect(participant.getByRole('button', { name: 'English' })).toHaveAttribute('aria-pressed', 'true');
    const card = participant.locator('[data-question-id]');
    const id = (await card.getAttribute('data-question-id'))!;
    const English = await participant.locator('.question-title').innerText();
    const control = participant.locator('.choices input').first();
    const picked = await control.count() ? await control.getAttribute('data-option-id') : null;
    const ranks = participant.locator('.ranking li');
    const ranking = picked ? [] : await ranks.evaluateAll(items => items.map(item => item.getAttribute('data-option-id')));
    if (picked) await control.check();
    else {
      [ranking[0], ranking[1]] = [ranking[1], ranking[0]];
      await participant.getByRole('button', { name: /^Move .* down$/ }).first().click();
      await expect(ranks.first()).toHaveAttribute('data-option-id', ranking[0]!);
    }
    const token = await participant.evaluate(() => sessionStorage.getItem('soul.participant'));
    const headers = { Authorization: 'Bearer ' + token };
    const before = await (await participant.request.get(base + '/api/v1/participant/session', { headers })).json();
    const translated = participant.waitForResponse(res => res.url().endsWith('/participant/language') && res.request().method() === 'POST');
    await participant.getByRole('button', { name: 'മലയാളം' }).click();
    const inMalayalam = await (await translated).json();
    await expect(card).toHaveAttribute('data-question-id', id);
    await expect(participant.locator('.question-title')).toContainText(/[\u0d00-\u0d7f]/u);
    expect(await participant.locator('.question-title').innerText()).not.toBe(English);
    expect(await participant.evaluate(() => document.documentElement.scrollWidth)).toBeLessThanOrEqual(420);
    await expect(participant.locator('.choices').first()).toContainText(/[\u0d00-\u0d7f]/u);
    if (picked) await expect(participant.locator('input[data-option-id="' + picked + '"]')).toBeChecked();
    else expect(await participant.locator('.ranking li').evaluateAll(items => items.map(item => item.getAttribute('data-option-id')))).toEqual(ranking);
    expect(Date.parse(inMalayalam.question.deadline) - Date.parse(before.question.deadline)).toBe(10_000);
    const retranslated = participant.waitForResponse(res => res.url().endsWith('/participant/language') && res.request().method() === 'POST');
    await participant.getByRole('button', { name: 'English' }).click();
    expect((await (await retranslated).json()).question.deadline).toBe(inMalayalam.question.deadline);
    const formats: Record<string, number> = {};
    for (let i = 1; i <= 30; i++) {
      await expect(participant.locator('.question-progress')).toContainText('Question ' + i + ' of 30');
      const format = (await participant.locator('.question-meta .overline').textContent())!.trim();
      formats[format] = (formats[format] ?? 0) + 1;
      if (i === 30) expect(format).toBe('Reflection');
      await answer(participant);
      if (i === 1) {
        await expect(admin.getByText('Preliminary deterministic analysis', { exact: true })).toBeVisible();
        await admin.getByRole('button', { name: 'Pause Live Preview' }).click();
        await expect(admin.getByText('Live preview paused. Progress continues above.')).toBeVisible();
      }
      if (i === 4) {
        await admin.getByRole('button', { name: 'Resume Live Preview' }).click();
        await expect(admin.getByText('Preliminary deterministic analysis', { exact: true })).toBeVisible();
      }
    }
    expect(formats).toEqual({ 'Situational Judgement': 12, 'Single Choice': 7, 'Multiple Selection': 4, 'Yes No': 4, 'Priority Ranking': 2, Reflection: 1 });
    await participant.getByRole('button', { name: 'Submit Soul Challenge' }).click();
    await expect(participant.getByText('Your Soul Summary is ready and awaiting administrator approval.')).toBeVisible({ timeout: 15_000 });
    expect((await participant.request.get(base + '/api/v1/participant/results', { headers })).status()).toBe(403);
    await admin.getByRole('link', { name: 'Open report' }).click();
    await expect(admin.getByRole('heading', { name: 'Overall conclusion', exact: true })).toBeVisible();
    await admin.getByRole('button', { name: 'മലയാളം' }).click();
    await expect(admin.getByRole('heading', { name: 'മൊത്തത്തിലുള്ള നിഗമനം', exact: true })).toBeVisible();
    await admin.getByRole('button', { name: 'Approve participant summary' }).click();
    await expect(admin.getByText('Approved revision', { exact: false })).toBeVisible();
    for (const language of ['English', 'Malayalam']) {
      const download = admin.waitForEvent('download');
      await admin.getByRole('button', { name: 'Download ' + language + ' PDF' }).click();
      expect((await download).suggestedFilename()).toMatch(/-(?:en|ml)\.pdf$/);
    }
    await admin.getByRole('button', { name: 'Reveal results' }).click();
    await admin.getByRole('button', { name: '60s', exact: true }).click();
    await admin.getByRole('button', { name: 'Confirm reveal' }).click();
    await expect(participant.getByRole('heading', { name: 'Your reflection results' })).toBeVisible();
    const visible = await (await participant.request.get(base + '/api/v1/participant/results', { headers })).json();
    await participant.getByRole('button', { name: 'മലയാളം' }).click();
    await expect(participant.getByRole('heading', { name: 'നിങ്ങളുടെ വിലയിരുത്തൽ ഫലം' })).toBeVisible();
    const inMalayalamResults = await (await participant.request.get(base + '/api/v1/participant/results', { headers })).json();
    expect(inMalayalamResults.expiresAt).toBe(visible.expiresAt);
    await expect(participant.getByRole('heading', { name: 'Soul Challenge പൂർത്തിയായി' })).toBeVisible({ timeout: 67_000 });
    expect((await participant.request.get(base + '/api/v1/participant/results', { headers })).status()).toBe(403);
  } finally { await participantContext.close(); await ctx.close(); }
});
