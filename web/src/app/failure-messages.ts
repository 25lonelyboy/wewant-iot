import { platformFailureMessages } from '@/shared/failure'
import type {
  ErrorCode,
  FailureMessageTables,
  FailureMessages,
  PartialFailureMessages,
} from '@/shared/failure'

const discoveredFeatureMessages = import.meta.glob<PartialFailureMessages>(
  '../features/*/failure-message.ts',
  { eager: true, import: 'default' },
)

/** 共享平台表与各功能文案表按文件路径稳定排序，避免聚合顺序受文件系统影响。 */
export const failureMessageTables: readonly PartialFailureMessages[] = [
  platformFailureMessages,
  ...Object.entries(discoveredFeatureMessages)
    .sort(([left], [right]) => left.localeCompare(right))
    .map(([, messages]) => messages),
]

function mergeFailureMessages(tables: readonly PartialFailureMessages[]): FailureMessages {
  return Object.assign({}, ...tables) as FailureMessages
}

type TableKeys<T> = T extends object ? keyof T : never
type FeatureTable = FailureMessageTables[keyof FailureMessageTables]
type CoveredCodes = keyof typeof platformFailureMessages | TableKeys<FeatureTable>
type ExhaustiveCoverage = [Exclude<ErrorCode, CoveredCodes>] extends [never]
  ? [Exclude<CoveredCodes, ErrorCode>] extends [never]
    ? true
    : false
  : false

// 编译期双向对账：任一注册码没有文案表归属，或任一表键不是注册码，都在此失败。
const exhaustiveCoverage: ExhaustiveCoverage = true
void exhaustiveCoverage

export const failureMessages: FailureMessages = mergeFailureMessages(failureMessageTables)
