import { defineFeatureRoutes } from '@/shared/navigation'

export default defineFeatureRoutes([
  {
    path: '/system-status',
    name: 'system-status',
    component: () => import('./SystemStatusView.vue'),
  },
])
