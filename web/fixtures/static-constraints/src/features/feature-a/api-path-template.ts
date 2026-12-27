// 故意违规：在功能 api/ 目录之外写模板字符串 API 路径。
export const thingPath = (id: string): string => `/api/v1/things/${id}`
