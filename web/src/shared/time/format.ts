declare const factoryTimeZoneBrand: unique symbol

/** 工厂时区（IANA 标识）。品牌类型让缺少时区的格式化在类型检查阶段失败。 */
export type FactoryTimeZone = string & { readonly [factoryTimeZoneBrand]: true }

export function asFactoryTimeZone(timeZone: string): FactoryTimeZone {
  try {
    new Intl.DateTimeFormat('en-US', { timeZone })
  } catch {
    throw new RangeError(`无法识别的工厂时区：${timeZone}`)
  }
  return timeZone as FactoryTimeZone
}

/** 按工厂时区把 UTC 时刻格式化为 `YYYY-MM-DD HH:mm:ss`（ADR-0007、ADR-0020）。 */
export function formatInstant(instant: string, timeZone: FactoryTimeZone): string {
  const date = new Date(instant)
  if (Number.isNaN(date.getTime())) throw new RangeError(`无法解析的时刻：${instant}`)

  const parts = new Intl.DateTimeFormat('en-US', {
    timeZone,
    year: 'numeric',
    month: '2-digit',
    day: '2-digit',
    hour: '2-digit',
    minute: '2-digit',
    second: '2-digit',
    hourCycle: 'h23',
  }).formatToParts(date)

  const part = (type: Intl.DateTimeFormatPartTypes): string =>
    parts.find((item) => item.type === type)?.value ?? ''

  return `${part('year')}-${part('month')}-${part('day')} ${part('hour')}:${part('minute')}:${part('second')}`
}
