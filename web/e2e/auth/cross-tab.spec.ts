import { expect, test } from '../fixtures'

test('两个标签页并发刷新只串行一次远端刷新且都恢复会话', async ({
  context,
  auth,
  adminBaseline,
}) => {
  const first = await context.newPage()
  await first.goto('/login')
  await auth.signIn(first)
  await first.waitForURL((url) => url.pathname === '/')
  await expect(first.getByTestId('account-display-name')).toHaveText(adminBaseline.username)

  const refreshRequests: string[] = []
  context.on('request', (request) => {
    const url = new URL(request.url())
    if (request.method() === 'POST' && url.pathname === '/api/v1/auth/refresh') {
      refreshRequests.push(request.url())
    }
  })

  const second = await context.newPage()
  await Promise.all([first.goto('/system-status'), second.goto('/system-status')])

  await expect(first.getByTestId('system-status-ok')).toBeVisible()
  await expect(second.getByTestId('system-status-ok')).toBeVisible()
  await expect(first.getByTestId('account-display-name')).toHaveText(adminBaseline.username)
  await expect(second.getByTestId('account-display-name')).toHaveText(adminBaseline.username)
  expect(refreshRequests).toHaveLength(1)
})

test('一个标签页登出经 BroadcastChannel 同步另一标签页退出并清理', async ({
  context,
  auth,
  adminBaseline,
}) => {
  const first = await context.newPage()
  await first.goto('/login')
  await auth.signIn(first)
  await first.waitForURL((url) => url.pathname === '/')
  await expect(first.getByTestId('account-display-name')).toHaveText(adminBaseline.username)

  const second = await context.newPage()
  await second.goto('/system-status')
  await expect(second.getByTestId('system-status-ok')).toBeVisible()
  await expect(second.getByTestId('account-display-name')).toHaveText(adminBaseline.username)

  await auth.signOut(first)
  await first.waitForURL((url) => url.pathname === '/login')
  await expect(first.getByRole('button', { name: '登录' })).toBeVisible()

  await second.waitForURL((url) => url.pathname === '/login')
  expect(new URL(second.url()).searchParams.get('redirect')).toBe('/system-status')
  await expect(second.getByRole('button', { name: '登录' })).toBeVisible()
  await expect(second.getByTestId('account-display-name')).toHaveCount(0)
  expect(await auth.refreshCookie(context)).toBeUndefined()
})
