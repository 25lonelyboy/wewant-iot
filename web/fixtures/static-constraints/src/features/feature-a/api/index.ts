// 合规：功能 API 目录允许写完整路径。
export const thingsPath = '/api/v1/things'

export const thingPath = (id: string): string => `/api/v1/things/${id}`
