import { test as base } from '@playwright/test'

import { readAdminBaseline } from './baseline'
import type { AdminBaseline } from './baseline'

export const test = base.extend<{ adminBaseline: AdminBaseline }>({
  adminBaseline: async ({}, use) => {
    await use(readAdminBaseline())
  },
})

export { expect } from '@playwright/test'
