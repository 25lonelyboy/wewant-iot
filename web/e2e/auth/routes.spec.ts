import { expect, test } from '../fixtures'

test('未认证跳登录并回跳原路径，独立路由跳转与刷新后恢复会话', async ({
  page,
  auth,
  adminBaseline,
}) => {
  await page.goto('/system-status?tab=1')
  await page.waitForURL((url) => url.pathname === '/login')
  expect(new URL(page.url()).searchParams.get('redirect')).toBe('/system-status?tab=1')
  await expect(page.getByLabel('登录名', { exact: true })).toBeVisible()
  await expect(page.getByRole('navigation', { name: '主导航' })).toHaveCount(0)

  await auth.signIn(page)
  await page.waitForURL(
    (url) => url.pathname === '/system-status' && url.searchParams.get('tab') === '1',
  )
  await expect(page.getByTestId('system-status-ok')).toBeVisible()
  await expect(page.getByTestId('account-display-name')).toHaveText(adminBaseline.username)

  await page.reload()
  await expect(page.getByTestId('system-status-ok')).toBeVisible()
  await expect(page.getByTestId('account-display-name')).toHaveText(adminBaseline.username)
  expect(new URL(page.url()).pathname).toBe('/system-status')
  expect(new URL(page.url()).searchParams.get('tab')).toBe('1')
  await expect(page.getByTestId('login-page')).toHaveCount(0)

  await page.getByRole('link', { name: '首页' }).click()
  await page.waitForURL((url) => url.pathname === '/')
  await expect(page.getByText('暂无业务页面')).toBeVisible()
  await expect(page.getByTestId('account-display-name')).toHaveText(adminBaseline.username)
})
