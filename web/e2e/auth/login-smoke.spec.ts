import { expect, test } from '../fixtures'

test('同源 HTTPS 登录后进入首页并显示当前账号', async ({ page, adminBaseline }) => {
  await page.goto('/login')
  await page.getByLabel('登录名', { exact: true }).fill(adminBaseline.username)
  await page.getByLabel('密码', { exact: true }).fill(adminBaseline.password)
  await page.getByRole('button', { name: '登录' }).click()

  await page.waitForURL((url) => url.pathname === '/')
  expect(new URL(page.url()).protocol).toBe('https:')
  await expect(page.getByTestId('account-display-name')).toHaveText(adminBaseline.username)
  await expect(page.getByRole('navigation', { name: '主导航' })).toContainText('首页')
})
