import { describe, expect, it } from 'vitest'

import { asFactoryTimeZone, formatInstant } from '../format'

const shanghai = asFactoryTimeZone('Asia/Shanghai')

describe('formatInstant', () => {
  it('formats a UTC instant in the factory time zone', () => {
    expect(formatInstant('2026-12-12T00:00:00.000Z', shanghai)).toBe('2026-12-12 08:00:00')
  })

  it('assigns across-day instants to the factory time zone date', () => {
    expect(formatInstant('2026-12-12T16:30:05.000Z', shanghai)).toBe('2026-12-13 00:30:05')
  })

  it('rejects unrecognized time zones', () => {
    expect(() => asFactoryTimeZone('Mars/Olympus')).toThrow(RangeError)
  })

  it('rejects unparsable instants', () => {
    expect(() => formatInstant('not-an-instant', shanghai)).toThrow(RangeError)
  })
})
