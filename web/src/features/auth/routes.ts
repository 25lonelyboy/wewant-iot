import { defineFeatureRoutes } from '@/shared/navigation'

export default defineFeatureRoutes([
  {
    path: '/login',
    name: 'login',
    component: () => import('./LoginView.vue'),
    meta: { public: true, standalone: true },
  },
  {
    path: '/change-password',
    name: 'change-password',
    component: () => import('./ChangePasswordView.vue'),
  },
])
