// 故意违规：直接调用无时区的时间格式化方法。
export const localTime = (instant: Date): string => instant.toLocaleString()
