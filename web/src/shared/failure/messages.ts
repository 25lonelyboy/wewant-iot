import type { PartialFailureMessages } from './types'

let currentFailureMessages: PartialFailureMessages | undefined

/** 安装当前应用的失败文案表；由应用壳或最小测试壳调用。 */
export function setFailureMessages(messages: PartialFailureMessages): void {
  currentFailureMessages = messages
}

/** 仅当仍是当前实例时清除，避免先卸载的壳误清新壳的文案表。 */
export function clearFailureMessages(messages: PartialFailureMessages): void {
  if (currentFailureMessages === messages) currentFailureMessages = undefined
}

/** 取当前应用的失败文案表；未安装时抛错，避免静默落到无文案状态。 */
export function getFailureMessages(): PartialFailureMessages {
  if (!currentFailureMessages) {
    throw new Error('共享失败文案表尚未安装：请先由应用壳安装当前实例。')
  }
  return currentFailureMessages
}
