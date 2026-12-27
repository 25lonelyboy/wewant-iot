// 故意违规：通过 window.fetch 直接发起请求。
export const load = (): Promise<Response> => window.fetch('https://example.com')
