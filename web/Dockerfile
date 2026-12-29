# 与根 package.json 钉住值对齐。
FROM node:24.13.0-alpine AS build
WORKDIR /src

RUN npm install --global pnpm@11.18.0
COPY package.json pnpm-lock.yaml pnpm-workspace.yaml ./
COPY web/package.json web/
COPY packages/api-client/package.json packages/api-client/
RUN pnpm install --frozen-lockfile --filter @wewant/web...
COPY web/ web/
COPY packages/api-client/ packages/api-client/
RUN pnpm --filter @wewant/web run build

FROM nginxinc/nginx-unprivileged:1.28-alpine AS runtime
COPY web/nginx.conf /etc/nginx/conf.d/default.conf
COPY --from=build /src/web/dist /usr/share/nginx/html
EXPOSE 8443
