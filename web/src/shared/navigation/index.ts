import type { RouteMeta, RouteRecordRaw } from 'vue-router'

declare module 'vue-router' {
  interface RouteMeta {
    public?: boolean
    standalone?: boolean
    nav?: NavigationMeta
  }
}

export interface NavigationMeta {
  label: string
  order: number
}

export interface NavigationItem {
  label: string
  order: number
  path: string
}

export interface NavigationRoute {
  path: string
  meta?: RouteMeta
}

export interface FeatureRouteManifest {
  source: string
  routes: unknown
}

export type FeatureRouteRecord = RouteRecordRaw

/** 功能路由清单的恒等约束入口：类型为 RouteRecordRaw，路由与 meta 形状由校验函数在开发与测试期检查。 */
export function defineFeatureRoutes(routes: FeatureRouteRecord[]): FeatureRouteRecord[] {
  return routes
}

function describeValue(value: unknown): string {
  if (typeof value === 'string') return JSON.stringify(value)
  if (value === null) return 'null'
  if (Array.isArray(value)) return '数组'
  if (typeof value === 'object') return '对象'
  if (typeof value === 'number' || typeof value === 'boolean' || typeof value === 'bigint') {
    return String(value)
  }
  if (typeof value === 'symbol') return 'symbol'
  if (typeof value === 'function') return '函数'
  return 'undefined'
}

function isRecord(value: unknown): value is Record<string, unknown> {
  return typeof value === 'object' && value !== null && !Array.isArray(value)
}

function validateMeta(source: string, name: string, meta: unknown): void {
  if (!isRecord(meta)) {
    throw new Error(
      `路由清单 ${source} 的路由 ${name} 的 meta 必须是对象，实际为 ${describeValue(meta)}`,
    )
  }
  for (const key of ['public', 'standalone'] as const) {
    const value = meta[key]
    if (value !== undefined && typeof value !== 'boolean') {
      throw new Error(
        `路由清单 ${source} 的路由 ${name} 的 meta.${key} 必须是布尔值，实际为 ${describeValue(value)}`,
      )
    }
  }
  const nav = meta.nav
  if (nav === undefined) return
  if (!isRecord(nav)) {
    throw new Error(
      `路由清单 ${source} 的路由 ${name} 的 meta.nav 必须是含 label 与 order 的对象，实际为 ${describeValue(nav)}`,
    )
  }
  if (typeof nav.label !== 'string' || nav.label.length === 0) {
    throw new Error(
      `路由清单 ${source} 的路由 ${name} 的 meta.nav.label 必须是非空字符串，实际为 ${describeValue(nav.label)}`,
    )
  }
  if (typeof nav.order !== 'number' || !Number.isFinite(nav.order)) {
    throw new Error(
      `路由清单 ${source} 的路由 ${name} 的 meta.nav.order 必须是有限数，实际为 ${describeValue(nav.order)}`,
    )
  }
}

/**
 * 校验一组路由清单（含装配层保留路由）：清单为数组、记录形状合法、组件为懒加载函数，
 * 且清单之间的 name 与 path 均不重复。失败信息带来源与冲突值。
 */
export function validateRouteManifests(manifests: readonly FeatureRouteManifest[]): void {
  if (!Array.isArray(manifests)) {
    throw new Error(`路由清单集合必须是数组，实际为 ${describeValue(manifests)}`)
  }
  const names = new Map<string, string>()
  const paths = new Map<string, string>()

  for (const manifest of manifests) {
    if (
      !isRecord(manifest) ||
      typeof manifest.source !== 'string' ||
      manifest.source.trim().length === 0
    ) {
      throw new Error(
        `路由清单来源名称必须是非空字符串，实际为 ${describeValue(manifest)}`,
      )
    }
    const source = manifest.source
    if (!Array.isArray(manifest.routes)) {
      throw new Error(
        `路由清单 ${source} 必须是数组，实际为 ${describeValue(manifest.routes)}`,
      )
    }
    manifest.routes.forEach((record: unknown, index: number) => {
      const position = `路由清单 ${source} 的第 ${index + 1} 条记录`
      if (!isRecord(record)) {
        throw new Error(`${position}必须是对象，实际为 ${describeValue(record)}`)
      }
      const path = record.path
      if (typeof path !== 'string' || path.length === 0 || !path.startsWith('/')) {
        throw new Error(
          `${position}的 path 必须是以 / 开头的非空字符串，实际为 ${describeValue(path)}`,
        )
      }
      const name = record.name
      if (typeof name !== 'string' || name.length === 0) {
        throw new Error(
          `路由清单 ${source} 的路由 ${path} 缺少非空字符串 name，实际为 ${describeValue(name)}`,
        )
      }
      if (typeof record.component !== 'function') {
        throw new Error(
          `路由清单 ${source} 的路由 ${name} 的 component 必须是懒加载函数，实际为 ${describeValue(record.component)}`,
        )
      }
      if (record.meta !== undefined) validateMeta(source, name, record.meta)
      const previousNameSource = names.get(name)
      if (previousNameSource !== undefined) {
        throw new Error(
          `路由 name 重复："${name}"（${source} 与 ${previousNameSource}）`,
        )
      }
      names.set(name, source)
      const previousPathSource = paths.get(path)
      if (previousPathSource !== undefined) {
        throw new Error(
          `路由 path 重复："${path}"（${source} 与 ${previousPathSource}）`,
        )
      }
      paths.set(path, source)
    })
  }
}

/** 只取带 meta.nav 的路由，按 order 升序稳定排序（同值保持输入顺序）。 */
export function collectNavigation(routes: readonly NavigationRoute[]): NavigationItem[] {
  const entries: Array<{ item: NavigationItem; index: number }> = []
  routes.forEach((route, index) => {
    const nav = route.meta?.nav
    if (!nav) return
    entries.push({
      index,
      item: { label: nav.label, order: nav.order, path: route.path },
    })
  })
  return entries
    .sort((left, right) => left.item.order - right.item.order || left.index - right.index)
    .map(({ item }) => item)
}
