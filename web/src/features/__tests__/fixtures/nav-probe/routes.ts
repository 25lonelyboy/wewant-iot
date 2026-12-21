import { defineFeatureRoutes } from '@/shared/navigation'

export default defineFeatureRoutes([
  {
    path: '/nav-probe-alpha',
    name: 'nav-probe-alpha',
    component: () => import('./NavProbeView.vue'),
    meta: { nav: { label: '探针甲', order: 20 } },
  },
  {
    path: '/nav-probe-beta',
    name: 'nav-probe-beta',
    component: () => import('./NavProbeView.vue'),
    meta: { nav: { label: '探针乙', order: 10 } },
  },
])
