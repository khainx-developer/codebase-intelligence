# Build context is the repository root (see docker-compose.yml).
FROM node:22-bookworm-slim AS build
WORKDIR /web
COPY tools/web/package.json tools/web/package-lock.json ./
RUN npm ci
COPY tools/web/ ./
RUN npm run build

FROM nginx:1.27-alpine
COPY docker/web.nginx.conf /etc/nginx/conf.d/default.conf
COPY --from=build /web/dist /usr/share/nginx/html
EXPOSE 80
