import { defineComponent } from 'vue'
import type { RouteRecordRaw } from 'vue-router'
import { describe, expect, it } from 'vitest'

import {
  collectNavigation,
  defineFeatureRoutes,
  validateRouteManifests,
} from '../index'
import type { FeatureRouteManifest } from '../index'

const StubView = defineComponent({
  name: 'StubView',
  setup: () => () => null,
})

const lazyComponent = () => Promise.resolve(StubView)

function manifest(source: string, routes: unknown): FeatureRouteManifest {
  return { source, routes }
}

describe('defineFeatureRoutes', () => {
  it('is an identity helper that returns the constrained route list', () => {
    const routes = defineFeatureRoutes([
      {
        path: '/',
        name: 'home',
        component: lazyComponent,
        meta: { nav: { label: '首页', order: 0 }, public: false, standalone: false },
      },
    ])

    expect(routes).toHaveLength(1)
    expect(routes[0]?.path).toBe('/')
    expect(routes[0]?.name).toBe('home')
    expect(routes[0]?.meta).toEqual({
      nav: { label: '首页', order: 0 },
      public: false,
      standalone: false,
    })
  })
})

describe('validateRouteManifests', () => {
  it('accepts well-formed manifests with typed meta fields', () => {
    expect(() =>
      validateRouteManifests([
        manifest('src/app/router/index.ts', [
          {
            path: '/',
            name: 'home',
            component: lazyComponent,
            meta: { nav: { label: '首页', order: 0 } },
          },
        ]),
        manifest('src/features/sample/routes.ts', [
          {
            path: '/login',
            name: 'login',
            component: lazyComponent,
            meta: { public: true, standalone: true },
          },
          {
            path: '/sample',
            name: 'sample',
            component: lazyComponent,
            meta: { nav: { label: '样例', order: -1 } },
          },
        ]),
      ]),
    ).not.toThrow()
  })

  it('rejects a manifest that is not an array', () => {
    expect(() => validateRouteManifests([manifest('src/features/bad/routes.ts', {})])).toThrow(
      /src\/features\/bad\/routes\.ts.*数组/,
    )
    expect(() =>
      validateRouteManifests([manifest('src/features/bad/routes.ts', undefined)]),
    ).toThrow(/src\/features\/bad\/routes\.ts.*数组/)
  })

  it('rejects records that are not objects', () => {
    for (const record of [null, 'route', 42]) {
      expect(() =>
        validateRouteManifests([manifest('src/features/bad/routes.ts', [record])]),
      ).toThrow(/src\/features\/bad\/routes\.ts 的第 1 条记录必须是对象/)
    }
  })

  it('rejects a missing, empty or non-rooted path', () => {
    for (const path of [undefined, '', 'sample', 123]) {
      expect(() =>
        validateRouteManifests([
          manifest('src/features/bad/routes.ts', [
            { path, name: 'sample', component: lazyComponent },
          ]),
        ]),
      ).toThrow(/src\/features\/bad\/routes\.ts 的第 1 条记录的 path/)
    }
  })

  it('rejects a missing or empty name', () => {
    for (const name of [undefined, '', 7]) {
      expect(() =>
        validateRouteManifests([
          manifest('src/features/bad/routes.ts', [
            { path: '/sample', name, component: lazyComponent },
          ]),
        ]),
      ).toThrow(/路由清单 src\/features\/bad\/routes\.ts 的路由 \/sample 缺少非空字符串 name/)
    }
  })

  it('rejects static component objects and missing components', () => {
    for (const component of [StubView, { render: () => null }, undefined]) {
      expect(() =>
        validateRouteManifests([
          manifest('src/features/bad/routes.ts', [
            { path: '/sample', name: 'sample', component },
          ]),
        ]),
      ).toThrow(
        /路由清单 src\/features\/bad\/routes\.ts 的路由 sample 的 component 必须是懒加载函数/,
      )
    }
  })

  it('rejects malformed meta and boolean flags', () => {
    for (const meta of [null, 'meta', []]) {
      expect(() =>
        validateRouteManifests([
          manifest('src/features/bad/routes.ts', [
            { path: '/sample', name: 'sample', component: lazyComponent, meta },
          ]),
        ]),
      ).toThrow(/路由清单 src\/features\/bad\/routes\.ts 的路由 sample 的 meta 必须是对象/)
    }
    for (const key of ['public', 'standalone'] as const) {
      expect(() =>
        validateRouteManifests([
          manifest('src/features/bad/routes.ts', [
            { path: '/sample', name: 'sample', component: lazyComponent, meta: { [key]: 'yes' } },
          ]),
        ]),
      ).toThrow(
        new RegExp(
          `路由清单 src/features/bad/routes\\.ts 的路由 sample 的 meta\\.${key} 必须是布尔值`,
        ),
      )
    }
  })

  it('rejects malformed navigation metadata', () => {
    const invalidNavs: unknown[] = [
      'nav',
      null,
      { label: '', order: 1 },
      { label: '样例' },
      { label: '样例', order: Number.NaN },
      { label: '样例', order: Number.POSITIVE_INFINITY },
      { label: '样例', order: '1' },
    ]
    for (const nav of invalidNavs) {
      expect(() =>
        validateRouteManifests([
          manifest('src/features/bad/routes.ts', [
            { path: '/sample', name: 'sample', component: lazyComponent, meta: { nav } },
          ]),
        ]),
      ).toThrow(/meta\.nav/)
    }
  })

  it('rejects duplicate route names across manifests with both sources and the conflict value', () => {
    expect(() =>
      validateRouteManifests([
        manifest('src/features/first/routes.ts', [
          { path: '/first', name: 'shared-name', component: lazyComponent },
        ]),
        manifest('src/features/second/routes.ts', [
          { path: '/second', name: 'shared-name', component: lazyComponent },
        ]),
      ]),
    ).toThrow(
      /路由 name 重复："shared-name"（src\/features\/second\/routes\.ts 与 src\/features\/first\/routes\.ts）/,
    )
  })

  it('rejects duplicate route paths across manifests with both sources and the conflict value', () => {
    expect(() =>
      validateRouteManifests([
        manifest('src/features/first/routes.ts', [
          { path: '/shared-path', name: 'first', component: lazyComponent },
        ]),
        manifest('src/features/second/routes.ts', [
          { path: '/shared-path', name: 'second', component: lazyComponent },
        ]),
      ]),
    ).toThrow(
      /路由 path 重复："\/shared-path"（src\/features\/second\/routes\.ts 与 src\/features\/first\/routes\.ts）/,
    )
  })

  it('rejects duplicates within one manifest and against reserved app routes', () => {
    expect(() =>
      validateRouteManifests([
        manifest('src/features/dup/routes.ts', [
          { path: '/one', name: 'dup', component: lazyComponent },
          { path: '/two', name: 'dup', component: lazyComponent },
        ]),
      ]),
    ).toThrow(/路由 name 重复："dup"/)

    expect(() =>
      validateRouteManifests([
        manifest('src/app/router/index.ts', [
          { path: '/', name: 'home', component: lazyComponent },
        ]),
        manifest('src/features/dup/routes.ts', [
          { path: '/', name: 'feature-home', component: lazyComponent },
        ]),
      ]),
    ).toThrow(/路由 path 重复："\/"（src\/features\/dup\/routes\.ts 与 src\/app\/router\/index\.ts）/)

    expect(() =>
      validateRouteManifests([
        manifest('src/app/router/index.ts', [
          { path: '/', name: 'home', component: lazyComponent },
        ]),
        manifest('src/features/dup/routes.ts', [
          { path: '/feature-home', name: 'home', component: lazyComponent },
        ]),
      ]),
    ).toThrow(/路由 name 重复："home"（src\/features\/dup\/routes\.ts 与 src\/app\/router\/index\.ts）/)
  })
})

describe('collectNavigation', () => {
  it('keeps only routes with navigation metadata sorted by order with stable ties', () => {
    const routes: RouteRecordRaw[] = [
      {
        path: '/third',
        name: 'third',
        component: lazyComponent,
        meta: { nav: { label: '丙', order: 2 } },
      },
      {
        path: '/login',
        name: 'login',
        component: lazyComponent,
        meta: { public: true, standalone: true },
      },
      {
        path: '/second',
        name: 'second',
        component: lazyComponent,
        meta: { nav: { label: '乙', order: 1 } },
      },
      {
        path: '/status',
        name: 'status',
        component: lazyComponent,
      },
      {
        path: '/fourth',
        name: 'fourth',
        component: lazyComponent,
        meta: { nav: { label: '丁', order: 2 } },
      },
      {
        path: '/first',
        name: 'first',
        component: lazyComponent,
        meta: { nav: { label: '甲', order: -1 } },
      },
    ]

    expect(collectNavigation(routes)).toEqual([
      { label: '甲', order: -1, path: '/first' },
      { label: '乙', order: 1, path: '/second' },
      { label: '丙', order: 2, path: '/third' },
      { label: '丁', order: 2, path: '/fourth' },
    ])
  })

  it('returns an empty list when no route declares navigation metadata', () => {
    const routes: RouteRecordRaw[] = [
      { path: '/login', name: 'login', component: lazyComponent, meta: { public: true } },
    ]

    expect(collectNavigation(routes)).toEqual([])
  })
})
