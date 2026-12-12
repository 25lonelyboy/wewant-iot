import { describe, expect, it } from 'vitest'

import { asFactoryTimeZone, formatInstant } from '../format'

const shanghai = asFactoryTimeZone('Asia/Shanghai')

describe('formatInstant', () => {
  it('按工厂时区格式化 UTC 时刻', () => {
    expect(formatInstant('2026-12-12T00:00:00.000Z', shanghai)).toBe('2026-12-12 08:00:00')
  })

  it('跨日按工厂时区归属', () => {
    expect(formatInstant('2026-12-12T16:30:05.000Z', shanghai)).toBe('2026-12-13 00:30:05')
  })

  it('拒绝无法识别的时区', () => {
    expect(() => asFactoryTimeZone('Mars/Olympus')).toThrow(RangeError)
  })

  it('拒绝无法解析的时刻', () => {
    expect(() => formatInstant('not-an-instant', shanghai)).toThrow(RangeError)
  })
})
