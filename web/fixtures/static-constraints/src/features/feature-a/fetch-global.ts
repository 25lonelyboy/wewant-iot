// 故意违规：直接调用全局 fetch。
export const load = (): Promise<Response> => fetch('https://example.com')
