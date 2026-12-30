import type { BrowserContext, Cookie, Page } from '@playwright/test'

import type { AdminBaseline } from './baseline'

export const REFRESH_COOKIE_NAME = '__Secure-wewant_refresh'

export interface AuthFixture {
  signIn(page: Page): Promise<void>
  signOut(page: Page): Promise<void>
  refreshCookie(context: BrowserContext): Promise<Cookie | undefined>
  requireRefreshCookie(context: BrowserContext): Promise<Cookie>
}

/** 认证用例共用的夹具 builder：登录/登出入口与浏览器 Cookie 读取集中一处，基线账号只读。 */
export function createAuthFixture(adminBaseline: AdminBaseline): AuthFixture {
  const refreshCookie = async (context: BrowserContext): Promise<Cookie | undefined> => {
    const cookies = await context.cookies()
    return cookies.find((cookie) => cookie.name === REFRESH_COOKIE_NAME)
  }

  return {
    async signIn(page) {
      await page.getByLabel('登录名', { exact: true }).fill(adminBaseline.username)
      await page.getByLabel('密码', { exact: true }).fill(adminBaseline.password)
      await page.getByRole('button', { name: '登录' }).click()
    },
    async signOut(page) {
      await page.getByTestId('account-menu-trigger').click()
      await page.getByTestId('logout-button').click()
    },
    refreshCookie,
    async requireRefreshCookie(context) {
      const cookie = await refreshCookie(context)
      if (!cookie) throw new Error('浏览器上下文缺少 refresh Cookie')
      return cookie
    },
  }
}
