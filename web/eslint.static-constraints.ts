import boundaries from 'eslint-plugin-boundaries'

import type { Linter } from 'eslint'

export const staticConstraintMessages = {
  apiPath: 'API 完整路径只能出现在功能自己的 API 目录（src/features/*/api/）。',
  browserTime: '时间格式化必须经共享时间工具并显式传入工厂时区（ADR-0007、ADR-0020）。',
  httpClient: 'HTTP 请求只能经共享装配模块（src/shared/http）。',
  apiClientImport: '客户端、错误类型与契约类型只能从共享装配模块（src/shared/http）导入。',
  globalFetch: 'HTTP 请求只能经共享装配模块（src/shared/http）。',
  failurePurity: '失败呈现模块只能做纯数据映射，不得依赖 Vue、Element Plus、功能层与装配层。',
  console: 'console 只能出现在日志 sink（src/shared/logging/sink.ts）。',
} as const

export const apiPathLiteralRule = {
  selector: 'Literal[value=/^\\/(api|health)(\\/|$)/]',
  message: staticConstraintMessages.apiPath,
}

export const apiPathTemplateRule = {
  selector: 'TemplateLiteral[quasis.0.value.raw=/^\\/(api|health)(\\/|$)/]',
  message: staticConstraintMessages.apiPath,
}

export const browserTimeRule = {
  selector: 'MemberExpression[property.name=/^toLocale/]',
  message: staticConstraintMessages.browserTime,
}

export const httpClientRule = {
  selector: 'MemberExpression[object.name=/^(window|globalThis)$/][property.name="fetch"]',
  message: staticConstraintMessages.httpClient,
}

export const apiClientImportRule = {
  paths: [
    {
      name: '@wewant/api-client',
      message: staticConstraintMessages.apiClientImport,
    },
  ],
}

export const failurePresentationRule = {
  paths: apiClientImportRule.paths,
  patterns: [
    {
      group: [
        'vue',
        'vue/*',
        'vue-router',
        'pinia',
        '@tanstack/vue-query',
        'element-plus',
        'element-plus/*',
        '@/features/*',
        '@/features/**',
        '@/app/*',
        '@/app/**',
      ],
      message: staticConstraintMessages.failurePurity,
    },
  ],
}

export const globalFetchRule = {
  name: 'fetch',
  message: staticConstraintMessages.globalFetch,
}

export const boundariesDependenciesRule = {
  default: 'disallow',
  policies: [
    {
      from: { element: { type: 'app' } },
      allow: { to: { element: { types: ['app', 'feature', 'shared'] } } },
    },
    {
      from: { element: { type: 'feature' } },
      allow: { to: { element: { type: 'shared' } } },
    },
    {
      from: { element: { type: 'feature' } },
      allow: {
        to: {
          element: {
            type: 'feature',
            captured: { feature: '{{ from.element.captured.feature }}' },
          },
        },
      },
    },
    {
      from: { element: { type: 'shared' } },
      allow: { to: { element: { type: 'shared' } } },
    },
  ],
}

export const consoleRule = {
  selector: 'MemberExpression[object.name=/^(window|globalThis)$/][property.name="console"]',
  message: staticConstraintMessages.console,
}

export interface BoundariesElement {
  type: string
  pattern: string
  capture?: string[]
}

export const staticConstraintBoundariesElements: BoundariesElement[] = [
  { type: 'app', pattern: 'src/app' },
  { type: 'feature', pattern: 'src/features/*', capture: ['feature'] },
  { type: 'shared', pattern: 'src/shared' },
]

export interface StaticConstraintConfigOptions {
  rootPath: string
  elements?: BoundariesElement[]
}

const importResolver = {
  typescript: { project: './tsconfig.json' },
  node: true,
}

export function createStaticConstraintConfigs(
  options: StaticConstraintConfigOptions,
): Linter.Config[] {
  const { rootPath, elements = staticConstraintBoundariesElements } = options

  const apiPathRules = [apiPathLiteralRule, apiPathTemplateRule]

  return [
    {
      name: 'app/boundaries',
      plugins: { boundaries },
      settings: {
        'boundaries/root-path': rootPath,
        'import/resolver': importResolver,
        'boundaries/elements': elements,
      },
      rules: {
        // 装配层 → 功能层 → 共享层；功能之间零引用，同一功能内部放行。
        'boundaries/dependencies': ['error', boundariesDependenciesRule],
      },
    },

    {
      name: 'app/console-rule',
      files: ['**/*.{vue,ts,mts,tsx}'],
      rules: {
        'no-console': 'error',
      },
    },

    {
      name: 'app/forbidden-in-src',
      files: ['src/**/*.{ts,vue}'],
      rules: {
        'no-restricted-globals': ['error', globalFetchRule],
        'no-restricted-imports': ['error', apiClientImportRule],
        'no-restricted-syntax': [
          'error',
          browserTimeRule,
          ...apiPathRules,
          httpClientRule,
          consoleRule,
        ],
      },
    },

    {
      name: 'app/failure-pure-data',
      files: ['src/shared/failure/**/*.{ts,vue}'],
      rules: {
        'no-restricted-imports': ['error', failurePresentationRule],
      },
    },

    {
      name: 'app/api-client-assembly',
      files: ['src/shared/http/index.ts'],
      rules: {
        'no-restricted-imports': 'off',
        'no-restricted-syntax': ['error', browserTimeRule, ...apiPathRules, consoleRule],
      },
    },

    {
      name: 'app/time-exception',
      files: ['src/shared/time/**/*.ts'],
      rules: {
        'no-restricted-syntax': ['error', ...apiPathRules, httpClientRule, consoleRule],
      },
    },

    {
      name: 'app/api-path-exception',
      files: ['src/features/*/api/**/*.ts'],
      rules: {
        'no-restricted-syntax': ['error', browserTimeRule, httpClientRule, consoleRule],
      },
    },

    {
      name: 'app/static-check-exceptions',
      files: ['src/**/__tests__/**/*.ts'],
      rules: {
        'no-restricted-syntax': 'off',
      },
    },

    {
      name: 'app/console-sink-exception',
      files: ['src/shared/logging/sink.ts'],
      rules: {
        'no-console': 'off',
      },
    },
  ]
}
