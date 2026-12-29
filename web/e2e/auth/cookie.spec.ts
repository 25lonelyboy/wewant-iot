import { expect, test } from '../fixtures'

test('refresh Cookie 在浏览器中执行属性、轮换并在登出后清除', async ({
  page,
  auth,
  adminBaseline,
}) => {
  await page.goto('/login')
  await auth.signIn(page)
  await page.waitForURL((url) => url.pathname === '/')
  await expect(page.getByTestId('account-display-name')).toHaveText(adminBaseline.username)

  const initial = await auth.requireRefreshCookie(page.context())
  expect(initial).toMatchObject({
    name: '__Secure-wewant_refresh',
    secure: true,
    httpOnly: true,
    sameSite: 'Lax',
    path: '/api/v1/auth',
  })
  expect(initial.value).not.toBe('')
  expect(initial.expires).toBeGreaterThan(Date.now() / 1000)

  const homeScriptCookie = await page.evaluate(() => document.cookie)
  expect(homeScriptCookie).not.toContain('__Secure-wewant_refresh')
  expect(homeScriptCookie).not.toContain(initial.value)

  // 认证命名空间路径与 Cookie Path 匹配，脚本仍不可读以验证浏览器执行 HttpOnly。
  await page.goto('/api/v1/auth/cookie-probe')
  const apiPathScriptCookie = await page.evaluate(() => document.cookie)
  expect(apiPathScriptCookie).not.toContain('__Secure-wewant_refresh')
  expect(apiPathScriptCookie).not.toContain(initial.value)

  await page.goto('/')
  await expect(page.getByTestId('account-display-name')).toHaveText(adminBaseline.username)
  const rotated = await auth.requireRefreshCookie(page.context())
  expect(rotated.value).not.toBe(initial.value)
  expect(rotated).toMatchObject({
    name: '__Secure-wewant_refresh',
    secure: true,
    httpOnly: true,
    sameSite: 'Lax',
    path: '/api/v1/auth',
  })

  await auth.signOut(page)
  await page.waitForURL((url) => url.pathname === '/login')
  await expect(page.getByRole('button', { name: '登录' })).toBeVisible()
  expect(await auth.refreshCookie(page.context())).toBeUndefined()
})
