import { test as base } from '@playwright/test'

import { createAuthFixture } from './auth'
import type { AuthFixture } from './auth'
import { readAdminBaseline } from './baseline'
import type { AdminBaseline } from './baseline'

export const test = base.extend<{ adminBaseline: AdminBaseline; auth: AuthFixture }>({
  adminBaseline: async ({}, use) => {
    await use(readAdminBaseline())
  },
  auth: async ({ adminBaseline }, use) => {
    await use(createAuthFixture(adminBaseline))
  },
})

export { expect } from '@playwright/test'
