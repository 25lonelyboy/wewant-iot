export { describeFailure } from './describe'
export { clearFailureMessages, getFailureMessages, setFailureMessages } from './messages'
export { platformFailureMessages } from './platform-failure-messages'
export { presentFailure } from './present'
export type {
  ErrorCode,
  FailureDescription,
  FailureKind,
  FailureMessage,
  FailureMessages,
  FailurePresentation,
  PartialFailureMessages,
} from './types'

/**
 * 功能失败文案表的编译期登记口：功能文件在声明自身文案表的同时扩展此接口，
 * 装配层据此双向对账所有注册码的文案归属；运行时聚合仍由装配层 glob 自动发现。
 */
export interface FailureMessageTables {
  readonly __registry?: never
}
